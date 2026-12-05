using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CourierTrack.Application.Services;

public interface IScanService
{
    Task<ScanResult> ScanAsync(ScanCommand command, CancellationToken ct = default);
}

public interface IDeliveryService
{
    Task<IReadOnlyList<Shipment>> RunSheetAsync(int? hubId, CancellationToken ct = default);
    Task<DeliveryAttempt> RecordAttemptAsync(AttemptCommand command, Stream? proofPhoto, string? photoName, CancellationToken ct = default);
}

/// <summary>Hub staff scan a parcel: every parcel of the shipment gets a scan event, the shipment changes state.</summary>
public sealed class ScanService(
    IShipmentRepository shipments,
    IRepository<ScanEvent> scans,
    IHubRepository hubs,
    IUnitOfWork uow,
    IShipmentEvents events,
    IClock clock,
    ILogger<ScanService> logger) : IScanService
{
    public async Task<ScanResult> ScanAsync(ScanCommand c, CancellationToken ct = default)
    {
        var shipment = await shipments.GetByAwbAsync(ShipmentService.Normalize(c.AwbNumber), true, ct)
                       ?? throw new NotFoundException("Shipment", c.AwbNumber);
        var hub = await hubs.GetByIdAsync(c.HubId, ct) ?? throw new NotFoundException("Hub", c.HubId);

        var status = shipment.ApplyScan(c.ScanType, hub.Id);
        var now = clock.UtcNow;

        await scans.AddRangeAsync(shipment.Parcels.Select(p => new ScanEvent
        {
            ParcelId = p.Id,
            HubId = hub.Id,
            ScanType = c.ScanType,
            ScannedById = c.ScannedById,
            ScannedAt = now,
            Remarks = c.Remarks
        }), ct);

        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Parcel scan {ScanType} for {Awb} at {Hub}", c.ScanType, shipment.AwbNumber, hub.Code);
        events.Raise(new ShipmentStatusChangedEventArgs(shipment.AwbNumber, status, hub.Code, now));
        return new ScanResult(shipment.AwbNumber, status, hub.Code, now);
    }
}

public sealed class DeliveryService(
    IShipmentRepository shipments,
    IUnitOfWork uow,
    IFileStorage storage,
    IShipmentEvents events,
    IClock clock) : IDeliveryService
{
    private static readonly string[] AllowedPhotoTypes = [".jpg", ".jpeg", ".png", ".webp"];

    public Task<IReadOnlyList<Shipment>> RunSheetAsync(int? hubId, CancellationToken ct = default)
        => shipments.ListOutForDeliveryAsync(hubId, ct);

    public async Task<DeliveryAttempt> RecordAttemptAsync(AttemptCommand c, Stream? proofPhoto, string? photoName, CancellationToken ct = default)
    {
        var shipment = await shipments.GetByAwbAsync(ShipmentService.Normalize(c.AwbNumber), true, ct)
                       ?? throw new NotFoundException("Shipment", c.AwbNumber);

        var attempt = shipment.RecordAttempt(c.Outcome, c.Reason, c.AgentId, c.Notes, clock.UtcNow);

        if (proofPhoto is not null && !string.IsNullOrEmpty(photoName) && c.Outcome == AttemptOutcome.Delivered)
        {
            var ext = Path.GetExtension(photoName).ToLowerInvariant();
            if (!AllowedPhotoTypes.Contains(ext)) throw new DomainException("Proof photo must be a JPG, PNG or WEBP image.");
            attempt.ProofPhotoUrl = await storage.SaveAsync($"{shipment.AwbNumber}-{attempt.AttemptNumber}{ext}", proofPhoto, $"image/{ext.TrimStart('.')}", ct);
        }

        await uow.SaveChangesAsync(ct);
        events.Raise(new ShipmentStatusChangedEventArgs(shipment.AwbNumber, shipment.Status, shipment.DestinationHub?.Code, clock.UtcNow));
        return attempt;
    }
}
