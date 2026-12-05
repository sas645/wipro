namespace CourierTrack.Domain.Entities;

/// <summary>
/// Aggregate root for a booking. All status changes go through methods on this class so the
/// lifecycle rules (state machine) live in one place – not scattered across controllers.
/// </summary>
public class Shipment : Entity
{
    public const int MaxDeliveryAttempts = 3;

    public string AwbNumber { get; set; } = string.Empty;

    public int CustomerId { get; set; }
    public AppUser Customer { get; set; } = null!;

    // Sender
    public string SenderName { get; set; } = string.Empty;
    public string SenderPhone { get; set; } = string.Empty;
    public string SenderAddress { get; set; } = string.Empty;
    public string SenderPincode { get; set; } = string.Empty;

    // Receiver
    public string ReceiverName { get; set; } = string.Empty;
    public string ReceiverPhone { get; set; } = string.Empty;
    public string ReceiverAddress { get; set; } = string.Empty;
    public string ReceiverPincode { get; set; } = string.Empty;

    public int OriginHubId { get; set; }
    public Hub OriginHub { get; set; } = null!;
    public int DestinationHubId { get; set; }
    public Hub DestinationHub { get; set; } = null!;
    public int? CurrentHubId { get; set; }
    public Hub? CurrentHub { get; set; }

    public int? RouteId { get; set; }
    public Route? Route { get; set; }

    public ServiceLevel ServiceLevel { get; set; } = ServiceLevel.Standard;
    public ShipmentStatus Status { get; private set; } = ShipmentStatus.Booked;

    public decimal DeclaredValue { get; set; }
    public bool IsInsured { get; set; }
    public decimal ChargeableWeightKg { get; set; }
    public decimal Price { get; set; }

    public DateTime PickupDate { get; set; }
    public DateTime PromisedDate { get; set; }
    public DateTime? RescheduledFor { get; set; }
    public DeliverySlot? RescheduledSlot { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUpdatedAt { get; set; } = DateTime.UtcNow;

    public byte[]? RowVersion { get; set; }

    public ICollection<Parcel> Parcels { get; set; } = new List<Parcel>();
    public ICollection<DeliveryAttempt> DeliveryAttempts { get; set; } = new List<DeliveryAttempt>();

    public bool IsClosed => Status is ShipmentStatus.Delivered or ShipmentStatus.Cancelled or ShipmentStatus.ReturnedToOrigin;

    /// <summary>Applies a hub scan and returns the new status. Throws if the scan is not allowed.</summary>
    public ShipmentStatus ApplyScan(ScanType scan, int hubId)
    {
        if (IsClosed)
            throw new DomainException($"Shipment {AwbNumber} is {Status} and can no longer be scanned.");

        var next = scan switch
        {
            ScanType.PickedUp => ShipmentStatus.PickedUp,
            ScanType.HubInbound => ShipmentStatus.AtHub,
            ScanType.HubOutbound => ShipmentStatus.InTransit,
            ScanType.OutForDelivery when hubId != DestinationHubId
                => throw new DomainException("Out-for-delivery can only be scanned at the destination hub."),
            ScanType.OutForDelivery => ShipmentStatus.OutForDelivery,
            ScanType.Exception => Status,
            _ => throw new DomainException($"Unknown scan type {scan}.")
        };

        CurrentHubId = hubId;
        SetStatus(next);
        return next;
    }

    public DeliveryAttempt RecordAttempt(AttemptOutcome outcome, FailureReason? reason, int? agentId, string? notes, DateTime when)
    {
        if (Status != ShipmentStatus.OutForDelivery)
            throw new DomainException("A delivery attempt can only be recorded while the shipment is out for delivery.");
        if (outcome == AttemptOutcome.Failed && reason is null)
            throw new DomainException("A failure reason is required for a failed attempt.");

        var attempt = new DeliveryAttempt
        {
            AttemptNumber = DeliveryAttempts.Count + 1,
            AgentId = agentId,
            Outcome = outcome,
            FailureReason = outcome == AttemptOutcome.Failed ? reason : null,
            Notes = notes,
            AttemptedAt = when
        };
        DeliveryAttempts.Add(attempt);

        if (outcome == AttemptOutcome.Delivered)
            SetStatus(ShipmentStatus.Delivered);
        else
            SetStatus(attempt.AttemptNumber >= MaxDeliveryAttempts ? ShipmentStatus.ReturnedToOrigin : ShipmentStatus.DeliveryFailed);

        return attempt;
    }

    public void Reschedule(DateTime date, DeliverySlot slot, DateTime today)
    {
        if (Status is not (ShipmentStatus.DeliveryFailed or ShipmentStatus.Rescheduled or ShipmentStatus.AtHub or ShipmentStatus.InTransit))
            throw new DomainException($"A shipment that is {Status} cannot be rescheduled.");
        if (date.Date <= today.Date)
            throw new DomainException("The new delivery date must be in the future.");
        if (date.Date > today.Date.AddDays(7))
            throw new DomainException("Deliveries can be rescheduled up to 7 days ahead.");

        RescheduledFor = date.Date;
        RescheduledSlot = slot;
        SetStatus(ShipmentStatus.Rescheduled);
    }

    public void Cancel()
    {
        if (Status != ShipmentStatus.Booked)
            throw new DomainException("Only shipments that have not been picked up can be cancelled.");
        SetStatus(ShipmentStatus.Cancelled);
    }

    private void SetStatus(ShipmentStatus status)
    {
        Status = status;
        LastUpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Only used by seeding and persistence; business code uses the methods above.</summary>
    public void ForceStatus(ShipmentStatus status) => SetStatus(status);
}
