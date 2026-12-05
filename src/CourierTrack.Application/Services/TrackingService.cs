using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;

namespace CourierTrack.Application.Services;

public interface ITrackingService
{
    Task<TrackingView?> TrackAsync(string awb, CancellationToken ct = default);
}

public sealed class TrackingService(IShipmentRepository shipments, IAwbGenerator awb) : ITrackingService
{
    public async Task<TrackingView?> TrackAsync(string awbNumber, CancellationToken ct = default)
    {
        var normalized = ShipmentService.Normalize(awbNumber);
        if (!awb.IsValid(normalized)) return null;

        var s = await shipments.GetByAwbAsync(normalized, includeTimeline: true, ct);
        return s is null ? null : Build(s);
    }

    public static TrackingView Build(Shipment s)
    {
        var steps = new List<TrackingStep>
        {
            new(s.CreatedAt, "Shipment booked", s.OriginHub.City, $"{s.Parcels.Count} parcel(s), {s.ChargeableWeightKg:0.##} kg chargeable, {s.ServiceLevel}", "booked")
        };

        // LINQ: flatten scans of every parcel, collapse duplicates (same hub + type) into one step.
        steps.AddRange(s.Parcels
            .SelectMany(p => p.ScanEvents)
            .OrderBy(e => e.ScannedAt).ThenBy(e => e.Id)
            .GroupBy(e => new { e.HubId, e.ScanType, Minute = e.ScannedAt.ToString("yyyyMMddHHmm") })
            .Select(g => g.OrderBy(e => e.ScannedAt).First())
            .Select(e => new TrackingStep(e.ScannedAt, ScanTitle(e.ScanType), $"{e.Hub.City}, {e.Hub.Code}", e.Remarks, e.ScanType.ToString().ToLowerInvariant())));

        steps.AddRange(s.DeliveryAttempts.Select(a => new TrackingStep(
            a.AttemptedAt,
            a.Outcome == AttemptOutcome.Delivered ? "Delivered" : $"Delivery attempt {a.AttemptNumber} failed",
            s.DestinationHub.City,
            a.Outcome == AttemptOutcome.Delivered ? a.Notes : Humanize(a.FailureReason?.ToString()),
            a.Outcome == AttemptOutcome.Delivered ? "delivered" : "failed")));

        if (s.RescheduledFor is { } when)
            steps.Add(new TrackingStep(s.LastUpdatedAt, "Delivery rescheduled", s.DestinationHub.City,
                $"New date {when:ddd, dd MMM}, {s.RescheduledSlot} slot", "rescheduled"));

        return new TrackingView(
            s.AwbNumber, s.Status, Humanize(s.Status.ToString())!,
            s.OriginHub.City, s.OriginHub.Code.Split('-')[0], s.DestinationHub.City, s.DestinationHub.Code.Split('-')[0],
            MaskName(s.ReceiverName), s.CreatedAt, s.PromisedDate, s.RescheduledFor, s.RescheduledSlot,
            Progress(s.Status),
            // Newest first; steps were added in chronological order, so the index breaks timestamp ties.
            steps.Select((step, i) => (step, i)).OrderByDescending(x => x.step.At).ThenByDescending(x => x.i).Select(x => x.step).ToList());
    }

    public static int Progress(ShipmentStatus status) => status switch
    {
        ShipmentStatus.Booked => 8,
        ShipmentStatus.PickedUp => 25,
        ShipmentStatus.InTransit => 50,
        ShipmentStatus.AtHub => 65,
        ShipmentStatus.OutForDelivery => 85,
        ShipmentStatus.DeliveryFailed or ShipmentStatus.Rescheduled => 80,
        ShipmentStatus.Delivered => 100,
        _ => 0
    };

    private static string ScanTitle(ScanType t) => t switch
    {
        ScanType.PickedUp => "Picked up from sender",
        ScanType.HubInbound => "Arrived at hub",
        ScanType.HubOutbound => "Departed hub",
        ScanType.OutForDelivery => "Out for delivery",
        _ => "Exception recorded"
    };

    /// <summary>"OutForDelivery" -> "Out for delivery".</summary>
    public static string? Humanize(string? pascal)
    {
        if (string.IsNullOrEmpty(pascal)) return pascal;
        var chars = pascal.SelectMany((ch, i) => i > 0 && char.IsUpper(ch) ? new[] { ' ', char.ToLowerInvariant(ch) } : new[] { ch });
        return new string(chars.ToArray());
    }

    /// <summary>Public tracking never shows full receiver names (privacy): "Ananya Rao" -> "Ananya R.".</summary>
    public static string MaskName(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 1 ? name : $"{parts[0]} {parts[^1][0]}.";
    }
}
