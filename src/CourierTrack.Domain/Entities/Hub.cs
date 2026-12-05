namespace CourierTrack.Domain.Entities;

public class Hub : Entity
{
    public string Code { get; set; } = string.Empty;   // e.g. BLR-01
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ScanEvent> ScanEvents { get; set; } = new List<ScanEvent>();
    public ICollection<RouteStop> RouteStops { get; set; } = new List<RouteStop>();

    /// <summary>Great-circle distance in km (Haversine) – used by zone pricing.</summary>
    public double DistanceTo(Hub other)
    {
        const double r = 6371;
        double ToRad(double d) => d * Math.PI / 180;
        var dLat = ToRad(other.Latitude - Latitude);
        var dLon = ToRad(other.Longitude - Longitude);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(Latitude)) * Math.Cos(ToRad(other.Latitude)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return r * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
