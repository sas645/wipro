using System.ComponentModel.DataAnnotations;
using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Shared;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

// Tracking service: a read model built purely from ParcelScanned events (database: CourierTrack_Tracking).
// Public reads are served cache-aside from Redis, so the hot path never touches SQL.
var builder = WebApplication.CreateBuilder(args);
builder.AddKeyVaultIfConfigured();

builder.Services.AddDbContext<TrackingDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("TrackingDb")));
builder.Services.AddCourierCache(builder.Configuration);
builder.Services.AddCourierJwt(builder.Configuration);
builder.Services.AddScoped<TrackingProjector>();
builder.Services.AddSingleton<IAwbGenerator, AwbGenerator>();
builder.Services.AddSubscriber<ParcelScanned>(builder.Configuration, Topics.ParcelEvents, Topics.TrackingSubscription,
    (sp, e, ct) => sp.GetRequiredService<TrackingProjector>().ApplyAsync(e, ct));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("public", w => { w.PermitLimit = 60; w.Window = TimeSpan.FromMinutes(1); });
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<TrackingDb>().Database.EnsureCreatedAsync();

app.UseExceptionHandler();
app.UseSecureHeaders();
app.UseInternalKeyGuard(app.Configuration);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapHealthChecks("/health");

// Public: anyone with an AWB can track (receiver name is masked in the read model).
app.MapGet("/api/tracking/{awb}", async (string awb, TrackingDb db, IDistributedCache cache, IAwbGenerator gen, CancellationToken ct) =>
{
    awb = awb.Trim().ToUpperInvariant();
    if (!gen.IsValid(awb)) return Results.Problem("Not a valid AWB number.", statusCode: 422);

    var view = await cache.GetOrSetAsync(TrackingProjector.CacheKey(awb), () => TrackingProjector.LoadAsync(db, awb, ct), TimeSpan.FromMinutes(10), ct);
    return view is null ? Results.NotFound() : Results.Ok(view);
}).RequireRateLimiting("public").WithName("Track").AllowAnonymous();

// Local-dev event delivery (Service Bus replaces this in Azure). Guarded by the internal key.
app.MapPost("/internal/events/ParcelScanned", async (ParcelScanned e, TrackingProjector projector, CancellationToken ct) =>
{
    await projector.ApplyAsync(e, ct);
    return Results.Accepted();
});

app.Run();

// ------------------------------------------------------------------ read model

public sealed class TrackingSnapshot
{
    [Key, MaxLength(12)] public string AwbNumber { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "";
    [MaxLength(10)] public string OriginCode { get; set; } = "";
    [MaxLength(60)] public string OriginCity { get; set; } = "";
    [MaxLength(10)] public string DestinationCode { get; set; } = "";
    [MaxLength(60)] public string DestinationCity { get; set; } = "";
    [MaxLength(120)] public string ReceiverMasked { get; set; } = "";
    public DateTime BookedAt { get; set; }
    public DateTime PromisedDate { get; set; }
    public DateTime? RescheduledFor { get; set; }
    [MaxLength(20)] public string? RescheduledSlot { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class TrackingEventRow
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    [MaxLength(12)] public string AwbNumber { get; set; } = "";
    [MaxLength(30)] public string EventType { get; set; } = "";
    [MaxLength(10)] public string HubCode { get; set; } = "";
    [MaxLength(60)] public string HubCity { get; set; } = "";
    [MaxLength(300)] public string? Detail { get; set; }
    public DateTime OccurredAt { get; set; }
}

public sealed class TrackingDb(DbContextOptions<TrackingDb> options) : DbContext(options)
{
    public DbSet<TrackingSnapshot> Snapshots => Set<TrackingSnapshot>();
    public DbSet<TrackingEventRow> Events => Set<TrackingEventRow>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<TrackingEventRow>().HasIndex(e => e.EventId).IsUnique();   // idempotent consumer
        b.Entity<TrackingEventRow>().HasIndex(e => new { e.AwbNumber, e.OccurredAt });
    }
}

public sealed class TrackingProjector(TrackingDb db, IDistributedCache cache, ILogger<TrackingProjector> logger)
{
    public static string CacheKey(string awb) => $"tracking:{awb}";

    public async Task ApplyAsync(ParcelScanned e, CancellationToken ct)
    {
        if (await db.Events.AnyAsync(x => x.EventId == e.EventId, ct)) return;   // duplicate delivery – ignore

        var snap = await db.Snapshots.FindAsync([e.AwbNumber], ct);
        if (snap is null)
        {
            snap = new TrackingSnapshot { AwbNumber = e.AwbNumber, BookedAt = e.OccurredAt };
            db.Snapshots.Add(snap);
        }
        snap.Status = e.Status;
        snap.OriginCode = e.OriginCode; snap.OriginCity = e.OriginCity;
        snap.DestinationCode = e.DestinationCode; snap.DestinationCity = e.DestinationCity;
        snap.ReceiverMasked = TrackingService.MaskName(e.ReceiverName);
        snap.PromisedDate = e.PromisedDate;
        snap.RescheduledFor = e.RescheduledFor;
        snap.RescheduledSlot = e.RescheduledSlot;
        snap.UpdatedAt = e.OccurredAt;

        db.Events.Add(new TrackingEventRow
        {
            EventId = e.EventId, AwbNumber = e.AwbNumber, EventType = e.EventType, HubCode = e.HubCode,
            HubCity = e.HubCity, Detail = e.Detail, OccurredAt = e.OccurredAt
        });
        await db.SaveChangesAsync(ct);

        // Write-through: refresh the cached status so the next read is instant and correct.
        await cache.RemoveAsync(CacheKey(e.AwbNumber), ct);
        logger.LogInformation("Tracking updated for {Awb}: {Status}", e.AwbNumber, e.Status);
    }

    public static async Task<TrackingView?> LoadAsync(TrackingDb db, string awb, CancellationToken ct)
    {
        var s = await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(x => x.AwbNumber == awb, ct);
        if (s is null) return null;
        var events = await db.Events.AsNoTracking().Where(x => x.AwbNumber == awb).OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id).ToListAsync(ct);
        var status = Enum.Parse<ShipmentStatus>(s.Status);

        return new TrackingView(s.AwbNumber, status, TrackingService.Humanize(s.Status)!,
            s.OriginCity, s.OriginCode.Split('-')[0], s.DestinationCity, s.DestinationCode.Split('-')[0], s.ReceiverMasked,
            s.BookedAt, s.PromisedDate, s.RescheduledFor,
            Enum.TryParse<DeliverySlot>(s.RescheduledSlot, out var slot) ? slot : null,
            TrackingService.Progress(status),
            events.Select(x => new TrackingStep(x.OccurredAt, Title(x.EventType), $"{x.HubCity}, {x.HubCode}", x.Detail, x.EventType.ToLowerInvariant() switch
            {
                "delivered" => "delivered", "deliveryfailed" => "failed", "rescheduled" => "rescheduled", var k => k
            })).ToList());
    }

    private static string Title(string type) => type switch
    {
        "Booked" => "Shipment booked",
        "PickedUp" => "Picked up from sender",
        "HubInbound" => "Arrived at hub",
        "HubOutbound" => "Departed hub",
        "OutForDelivery" => "Out for delivery",
        "Delivered" => "Delivered",
        "DeliveryFailed" => "Delivery attempt failed",
        "Rescheduled" => "Delivery rescheduled",
        "ReturnedToOrigin" => "Returning to sender",
        _ => TrackingService.Humanize(type)!
    };
}
