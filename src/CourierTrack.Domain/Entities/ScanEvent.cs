namespace CourierTrack.Domain.Entities;

public class ScanEvent : Entity
{
    public int ParcelId { get; set; }
    public Parcel Parcel { get; set; } = null!;

    public int HubId { get; set; }
    public Hub Hub { get; set; } = null!;

    public int? ScannedById { get; set; }
    public AppUser? ScannedBy { get; set; }

    public ScanType ScanType { get; set; }
    public DateTime ScannedAt { get; set; } = DateTime.UtcNow;
    public string? Remarks { get; set; }
}
