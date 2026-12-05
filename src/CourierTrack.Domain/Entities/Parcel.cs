namespace CourierTrack.Domain.Entities;

public class Parcel : Entity
{
    public int ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;

    public string ParcelNumber { get; set; } = string.Empty; // AWB + "-01"
    public string Description { get; set; } = string.Empty;
    public decimal WeightKg { get; set; }
    public decimal LengthCm { get; set; }
    public decimal WidthCm { get; set; }
    public decimal HeightCm { get; set; }

    public ICollection<ScanEvent> ScanEvents { get; set; } = new List<ScanEvent>();

    /// <summary>Industry-standard volumetric weight (L x W x H / 5000).</summary>
    public decimal VolumetricWeightKg => Math.Round(LengthCm * WidthCm * HeightCm / 5000m, 2);

    /// <summary>Billing uses whichever is higher: actual or volumetric weight.</summary>
    public decimal ChargeableWeightKg => Math.Max(WeightKg, VolumetricWeightKg);
}
