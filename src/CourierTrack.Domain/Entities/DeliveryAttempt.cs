namespace CourierTrack.Domain.Entities;

public class DeliveryAttempt : Entity
{
    public int ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;

    public int? AgentId { get; set; }
    public AppUser? Agent { get; set; }

    public int AttemptNumber { get; set; }
    public DateTime AttemptedAt { get; set; } = DateTime.UtcNow;
    public AttemptOutcome Outcome { get; set; }
    public FailureReason? FailureReason { get; set; }
    public string? Notes { get; set; }

    /// <summary>Proof-of-delivery photo (only captured when the POD feature flag is on).</summary>
    public string? ProofPhotoUrl { get; set; }
}

/// <summary>Audit row written by the SQL trigger <c>trg_Shipments_StatusAudit</c>, never by EF directly.</summary>
public class ShipmentStatusHistory
{
    public long Id { get; set; }
    public int ShipmentId { get; set; }
    public ShipmentStatus? OldStatus { get; set; }
    public ShipmentStatus NewStatus { get; set; }
    public DateTime ChangedAt { get; set; }
}
