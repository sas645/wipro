using System.ComponentModel.DataAnnotations;
using CourierTrack.Application;
using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using CourierTrack.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CourierTrack.ShipmentApi.Controllers;

// ------------------------------------------------------------------ DTOs (input validation via Data Annotations)

public sealed record TokenRequest([Required, EmailAddress] string Email, [Required, StringLength(64, MinimumLength = 6)] string Password);
public sealed record TokenResponse(string AccessToken, string Role, string Name, DateTime ExpiresAt);

public sealed record ParcelDto(
    [Required, StringLength(200)] string Description,
    [Range(0.05, 50)] decimal WeightKg,
    [Range(1, 150)] decimal LengthCm,
    [Range(1, 150)] decimal WidthCm,
    [Range(1, 150)] decimal HeightCm);

public sealed record BookRequest(
    [Required, StringLength(120)] string SenderName,
    [Required, RegularExpression("^[6-9][0-9]{9}$")] string SenderPhone,
    [Required, StringLength(300, MinimumLength = 10)] string SenderAddress,
    [Required, RegularExpression("^[1-9][0-9]{5}$")] string SenderPincode,
    [Required, StringLength(120)] string ReceiverName,
    [Required, RegularExpression("^[6-9][0-9]{9}$")] string ReceiverPhone,
    [Required, StringLength(300, MinimumLength = 10)] string ReceiverAddress,
    [Required, RegularExpression("^[1-9][0-9]{5}$")] string ReceiverPincode,
    ServiceLevel ServiceLevel,
    [Range(0, 500000)] decimal DeclaredValue,
    bool IsInsured,
    DateTime PickupDate,
    [Required, MinLength(1), MaxLength(10)] List<ParcelDto> Parcels);

public sealed record ScanRequest([Required, RegularExpression("^CT[0-9]{10}$")] string AwbNumber, [Required] string HubCode, ScanType ScanType, [StringLength(250)] string? Remarks);
public sealed record AttemptRequest(AttemptOutcome Outcome, FailureReason? Reason, [StringLength(300)] string? Notes);
public sealed record RescheduleRequest([Required] DateTime Date, DeliverySlot Slot);

public sealed record ShipmentSummary(string AwbNumber, string Status, string Origin, string Destination, string Receiver, decimal Price, DateTime PromisedDate, DateTime? RescheduledFor);

internal static class Map
{
    public static ShipmentSummary ToSummary(this Shipment s) => new(s.AwbNumber, s.Status.ToString(), s.OriginHub.City, s.DestinationHub.City,
        s.ReceiverName, s.Price, s.PromisedDate, s.RescheduledFor);

    public static ParcelScanned ToEvent(this Shipment s, string eventType, Hub? hub, string? detail) => new(
        Guid.NewGuid(), s.AwbNumber, eventType, s.Status.ToString(),
        hub?.Code ?? s.CurrentHub?.Code ?? s.OriginHub.Code, hub?.City ?? s.CurrentHub?.City ?? s.OriginHub.City,
        s.OriginHub.Code, s.OriginHub.City, s.DestinationHub.Code, s.DestinationHub.City,
        s.ReceiverName, s.ReceiverPhone, s.PromisedDate, s.RescheduledFor, s.RescheduledSlot?.ToString(), detail, DateTime.UtcNow);
}

/// <summary>Turns business-rule violations into RFC 7807 problem responses.</summary>
public sealed class DomainProblemFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DomainException ex) return;
        var status = ex is NotFoundException ? 404 : 422;
        context.Result = new ObjectResult(new ProblemDetails { Title = "Request could not be completed", Detail = ex.Message, Status = status }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}

// ------------------------------------------------------------------ Auth

[ApiController, Route("api/auth")]
public sealed class AuthController(IAccountService accounts, JwtOptions jwt) : ControllerBase
{
    /// <summary>Exchange email + password for a JWT carrying one of the four roles.</summary>
    [HttpPost("token"), AllowAnonymous]
    public async Task<ActionResult<TokenResponse>> Token(TokenRequest req, CancellationToken ct)
    {
        var user = await accounts.ValidateAsync(req.Email, req.Password, ct);
        if (user is null) return Unauthorized(new ProblemDetails { Title = "Invalid credentials", Status = 401 });
        var token = ServiceDefaults.IssueToken(jwt, user.Id.ToString(), user.FullName, user.Email, user.Role.ToString(), user.HubId?.ToString());
        return new TokenResponse(token, user.Role.ToString(), user.FullName, DateTime.UtcNow.AddMinutes(jwt.LifetimeMinutes));
    }
}

// ------------------------------------------------------------------ Shipments

[ApiController, Route("api/shipments"), Authorize, TypeFilter(typeof(DomainProblemFilter))]
public sealed class ShipmentsController(IShipmentService shipments, IPricingService pricing, IEventBus bus) : ControllerBase
{
    private int CurrentUserId => int.Parse(User.UserId() ?? "0");

    [HttpPost("quote"), AllowAnonymous]
    public Task<PriceBreakdown> Quote(BookRequest r, CancellationToken ct) => pricing.QuoteAsync(new QuoteRequest(
        r.SenderPincode, r.ReceiverPincode, r.ServiceLevel, r.Parcels.Select(p => new ParcelInput(p.Description, p.WeightKg, p.LengthCm, p.WidthCm, p.HeightCm)).ToList(),
        r.DeclaredValue, r.IsInsured), ct);

    [HttpPost, Authorize(Policy = "Customer")]
    public async Task<ActionResult<BookingResult>> Book(BookRequest r, CancellationToken ct)
    {
        var result = await shipments.BookAsync(new BookShipmentCommand(CurrentUserId,
            r.SenderName, r.SenderPhone, r.SenderAddress, r.SenderPincode, r.ReceiverName, r.ReceiverPhone, r.ReceiverAddress, r.ReceiverPincode,
            r.ServiceLevel, r.DeclaredValue, r.IsInsured, r.PickupDate,
            r.Parcels.Select(p => new ParcelInput(p.Description, p.WeightKg, p.LengthCm, p.WidthCm, p.HeightCm)).ToList()), ct);

        var s = await shipments.GetAsync(result.AwbNumber, ct);
        await bus.PublishAsync(Topics.ParcelEvents, s.ToEvent("Booked", s.OriginHub, "Shipment booked"), ct);
        return CreatedAtAction(nameof(Get), new { awb = result.AwbNumber }, result);
    }

    [HttpGet("mine"), Authorize(Policy = "Customer")]
    public async Task<IEnumerable<ShipmentSummary>> Mine(CancellationToken ct)
        => (await shipments.ListForCustomerAsync(CurrentUserId, ct)).Select(s => s.ToSummary());

    [HttpGet("{awb:regex(^CT[[0-9]]{{10}}$)}")]
    public async Task<ActionResult<ShipmentSummary>> Get(string awb, CancellationToken ct)
    {
        var s = await shipments.GetAsync(awb, ct);
        if (User.IsInRole(Roles.Customer) && s.CustomerId != CurrentUserId) return Forbid();
        return s.ToSummary();
    }

    /// <summary>Customer (or the M4 agent acting for them) picks a new delivery date after a failed attempt.</summary>
    [HttpPost("{awb}/reschedule"), Authorize(Policy = "Customer")]
    public async Task<ActionResult<ShipmentSummary>> Reschedule(string awb, RescheduleRequest r, CancellationToken ct)
    {
        var s = await shipments.GetAsync(awb, ct);
        if (User.IsInRole(Roles.Customer) && s.CustomerId != CurrentUserId) return Forbid();
        await shipments.RescheduleAsync(awb, r.Date, r.Slot, ct);
        s = await shipments.GetAsync(awb, ct);
        await bus.PublishAsync(Topics.ParcelEvents, s.ToEvent("Rescheduled", s.DestinationHub, $"New date {r.Date:dd MMM}, {r.Slot} slot"), ct);
        return s.ToSummary();
    }

    [HttpGet("search"), Authorize(Policy = "HubOps")]
    public async Task<IEnumerable<ShipmentSummary>> Search(string? q, ShipmentStatus? status, CancellationToken ct)
        => (await shipments.SearchAsync(q, status, null, ct)).Select(s => s.ToSummary());
}

// ------------------------------------------------------------------ Hub operations

[ApiController, Route("api/scans"), Authorize(Policy = "HubOps"), TypeFilter(typeof(DomainProblemFilter))]
public sealed class ScansController(IScanService scans, IHubRepository hubs, IShipmentService shipments, IEventBus bus) : ControllerBase
{
    /// <summary>Records a hub scan and publishes <see cref="ParcelScanned"/> to Service Bus.</summary>
    [HttpPost]
    public async Task<ActionResult<ScanResult>> Scan(ScanRequest r, CancellationToken ct)
    {
        var hub = await hubs.GetByCodeAsync(r.HubCode.ToUpperInvariant(), ct) ?? throw new NotFoundException("Hub", r.HubCode);
        var result = await scans.ScanAsync(new ScanCommand(r.AwbNumber, hub.Id, r.ScanType, int.Parse(User.UserId() ?? "0"), r.Remarks), ct);
        var s = await shipments.GetAsync(r.AwbNumber, ct);
        await bus.PublishAsync(Topics.ParcelEvents, s.ToEvent(r.ScanType.ToString(), hub, r.Remarks), ct);
        return result;
    }
}

[ApiController, Route("api/deliveries"), Authorize(Policy = "Delivery"), TypeFilter(typeof(DomainProblemFilter))]
public sealed class DeliveriesController(IDeliveryService deliveries, IShipmentService shipments, IEventBus bus) : ControllerBase
{
    [HttpGet("run-sheet")]
    public async Task<IEnumerable<ShipmentSummary>> RunSheet(CancellationToken ct)
    {
        int? hub = int.TryParse(User.FindFirst("hub_id")?.Value, out var h) ? h : null;
        return (await deliveries.RunSheetAsync(User.IsInRole(Roles.Admin) ? null : hub, ct)).Select(s => s.ToSummary());
    }

    [HttpPost("{awb}/attempts")]
    public async Task<IActionResult> Attempt(string awb, AttemptRequest r, CancellationToken ct)
    {
        var attempt = await deliveries.RecordAttemptAsync(new AttemptCommand(awb, r.Outcome, r.Reason, int.Parse(User.UserId() ?? "0"), r.Notes), null, null, ct);
        var s = await shipments.GetAsync(awb, ct);
        var type = r.Outcome == AttemptOutcome.Delivered ? "Delivered" : "DeliveryFailed";
        await bus.PublishAsync(Topics.ParcelEvents, s.ToEvent(type, s.DestinationHub, r.Notes ?? r.Reason?.ToString()), ct);
        if (r.Outcome == AttemptOutcome.Failed && s.Status == ShipmentStatus.DeliveryFailed)
            await bus.PublishAsync(Topics.DeliveryFailedQueue, s.ToEvent(type, s.DestinationHub, r.Reason?.ToString()), ct); // starts the Durable reschedule workflow
        return Ok(new { attempt.AttemptNumber, Status = s.Status.ToString() });
    }
}

[ApiController, Route("api/hubs")]
public sealed class HubsController(IHubService hubs) : ControllerBase
{
    [HttpGet, AllowAnonymous]
    public async Task<IEnumerable<object>> List(CancellationToken ct)
        => (await hubs.ListAsync(ct)).Select(h => new { h.Code, h.Name, h.City, h.State, h.Pincode });
}

// ------------------------------------------------------------------ Internal endpoints used by Azure Functions

[ApiController, Route("internal/shipments"), AllowAnonymous, TypeFilter(typeof(DomainProblemFilter))]
public sealed class InternalController(IShipmentRepository repo, IUnitOfWork uow, IEventBus bus) : ControllerBase
{
    /// <summary>Timer function: shipments with no movement for N hours (stuck parcels).</summary>
    [HttpGet("stale")]
    public async Task<IEnumerable<ShipmentSummary>> Stale(int hours = 48, CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddHours(-hours);
        var list = await repo.SearchAsync(null, null, null, 500, ct);
        return list.Where(s => !s.IsClosed && s.Status != ShipmentStatus.Booked && s.LastUpdatedAt < cutoff).Select(s => s.ToSummary());
    }

    /// <summary>
    /// Full event history of one shipment, rebuilt from the system of record. Tracking calls this when it has
    /// never seen an AWB (e.g. data that existed before the event bus did) so its read model can catch up.
    /// Event ids are derived from the source rows, so applying the same history twice changes nothing.
    /// </summary>
    [HttpGet("{awb}/history")]
    public async Task<ActionResult<IEnumerable<ParcelScanned>>> History(string awb, CancellationToken ct)
    {
        var s = await repo.GetByAwbAsync(awb, includeTimeline: true, ct);
        if (s is null) return NotFound();

        var events = new List<ParcelScanned> { At(s.ToEvent("Booked", s.OriginHub, "Shipment booked"), $"{awb}:booked", s.CreatedAt) };

        // A multi-parcel shipment is scanned parcel by parcel; show each movement once.
        events.AddRange(s.Parcels.SelectMany(p => p.ScanEvents)
            .Where(e => e.ScanType != ScanType.Exception)
            .GroupBy(e => (e.ScanType, e.HubId, e.ScannedAt.Ticks / TimeSpan.TicksPerMinute))
            .Select(g => g.OrderBy(e => e.Id).First())
            .Select(e => At(s.ToEvent(e.ScanType.ToString(), e.Hub, e.Remarks), $"{awb}:scan:{e.Id}", e.ScannedAt)));

        events.AddRange(s.DeliveryAttempts.Select(a => At(
            s.ToEvent(a.Outcome == AttemptOutcome.Delivered ? "Delivered" : "DeliveryFailed", s.DestinationHub,
                a.Outcome == AttemptOutcome.Delivered ? $"Attempt {a.AttemptNumber}" : $"Attempt {a.AttemptNumber}: {a.FailureReason}"),
            $"{awb}:attempt:{a.Id}", a.AttemptedAt)));

        if (s.Status is ShipmentStatus.Rescheduled or ShipmentStatus.ReturnedToOrigin)
            events.Add(At(s.ToEvent(s.Status.ToString(), s.Status == ShipmentStatus.Rescheduled ? s.DestinationHub : s.OriginHub, null),
                $"{awb}:{s.Status}", s.LastUpdatedAt));

        return events.OrderBy(e => e.OccurredAt).ToList();

        static ParcelScanned At(ParcelScanned e, string key, DateTime when) =>
            e with { EventId = new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(key))), OccurredAt = when };
    }

    /// <summary>Durable function timeout: customer never rescheduled, so send the parcel back.</summary>
    [HttpPost("{awb}/return-to-origin")]
    public async Task<IActionResult> ReturnToOrigin(string awb, CancellationToken ct)
    {
        var s = await repo.GetByAwbAsync(awb, true, ct) ?? throw new NotFoundException("Shipment", awb);
        if (s.Status != ShipmentStatus.DeliveryFailed) return NoContent();   // customer already acted
        s.ForceStatus(ShipmentStatus.ReturnedToOrigin);
        await uow.SaveChangesAsync(ct);
        await bus.PublishAsync(Topics.ParcelEvents, s.ToEvent("ReturnedToOrigin", s.OriginHub, "No reschedule within 48 hours"), ct);
        return Ok();
    }
}
