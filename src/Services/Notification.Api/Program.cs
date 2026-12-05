using System.ComponentModel.DataAnnotations;
using CourierTrack.Shared;
using Microsoft.EntityFrameworkCore;

// Notification service: turns parcel events into customer messages (database: CourierTrack_Notifications).
var builder = WebApplication.CreateBuilder(args);
builder.AddKeyVaultIfConfigured();

builder.Services.AddDbContext<NotificationDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("NotificationDb")));
builder.Services.AddCourierJwt(builder.Configuration);
builder.Services.AddSingleton<INotificationSender, LogNotificationSender>();
builder.Services.AddScoped<ParcelNotifier>();
builder.Services.AddSubscriber<ParcelScanned>(builder.Configuration, Topics.ParcelEvents, Topics.NotificationSubscription,
    (sp, e, ct) => sp.GetRequiredService<ParcelNotifier>().HandleAsync(e, ct));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<NotificationDb>().Database.EnsureCreatedAsync();

app.UseExceptionHandler();
app.UseSecureHeaders();
app.UseInternalKeyGuard(app.Configuration);
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapHealthChecks("/health");

app.MapGet("/api/notifications/{awb}", async (string awb, NotificationDb db, CancellationToken ct) =>
    await db.Notifications.AsNoTracking().Where(n => n.AwbNumber == awb.ToUpper()).OrderByDescending(n => n.CreatedAt)
        .Select(n => new { n.Channel, n.Recipient, n.Message, n.CreatedAt, n.Delivered }).ToListAsync(ct))
   .RequireAuthorization("Customer");

app.MapPost("/internal/events/ParcelScanned", async (ParcelScanned e, ParcelNotifier notifier, CancellationToken ct) =>
{
    await notifier.HandleAsync(e, ct);
    return Results.Accepted();
});

app.Run();

public sealed class NotificationLog
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    [MaxLength(12)] public string AwbNumber { get; set; } = "";
    [MaxLength(10)] public string Channel { get; set; } = "SMS";
    [MaxLength(20)] public string Recipient { get; set; } = "";
    [MaxLength(320)] public string Message { get; set; } = "";
    public bool Delivered { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class NotificationDb(DbContextOptions<NotificationDb> options) : DbContext(options)
{
    public DbSet<NotificationLog> Notifications => Set<NotificationLog>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<NotificationLog>().HasIndex(n => n.EventId).IsUnique();
        b.Entity<NotificationLog>().HasIndex(n => n.AwbNumber);
    }
}

public interface INotificationSender
{
    Task<bool> SendAsync(string channel, string recipient, string message, CancellationToken ct);
}

/// <summary>Dev sender: writes to the log. Swap for Azure Communication Services SMS in production.</summary>
public sealed class LogNotificationSender(ILogger<LogNotificationSender> logger) : INotificationSender
{
    public Task<bool> SendAsync(string channel, string recipient, string message, CancellationToken ct)
    {
        logger.LogInformation("[{Channel} -> {Recipient}] {Message}", channel, recipient, message);
        return Task.FromResult(true);
    }
}

public sealed class ParcelNotifier(NotificationDb db, INotificationSender sender)
{
    public async Task HandleAsync(ParcelScanned e, CancellationToken ct)
    {
        if (await db.Notifications.AnyAsync(n => n.EventId == e.EventId, ct)) return; // idempotent
        var text = Compose(e);
        if (text is null) return;   // not every scan deserves a text message

        var masked = e.ReceiverPhone.Length >= 4 ? new string('x', e.ReceiverPhone.Length - 4) + e.ReceiverPhone[^4..] : e.ReceiverPhone;
        var ok = await sender.SendAsync("SMS", e.ReceiverPhone, text, ct);
        db.Notifications.Add(new NotificationLog { EventId = e.EventId, AwbNumber = e.AwbNumber, Recipient = masked, Message = text, Delivered = ok, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
    }

    internal static string? Compose(ParcelScanned e) => e.EventType switch
    {
        "Booked" => $"CourierTrack: shipment {e.AwbNumber} from {e.OriginCity} is booked. Expected by {e.PromisedDate:dd MMM}.",
        "HubInbound" when e.HubCode == e.DestinationCode => $"CourierTrack: {e.AwbNumber} has reached {e.HubCity}. Delivery is next.",
        "OutForDelivery" => $"CourierTrack: {e.AwbNumber} is out for delivery today. Keep your phone handy.",
        "Delivered" => $"CourierTrack: {e.AwbNumber} was delivered. Thank you!",
        "DeliveryFailed" => $"CourierTrack: we missed you. Reschedule {e.AwbNumber} within 48 hours or it returns to the sender.",
        "Rescheduled" => $"CourierTrack: {e.AwbNumber} will now be delivered on {e.RescheduledFor:dd MMM} ({e.RescheduledSlot}).",
        "ReturnedToOrigin" => $"CourierTrack: {e.AwbNumber} is being returned to the sender.",
        _ => null
    };
}
