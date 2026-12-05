using CourierTrack.Domain;

namespace CourierTrack.Application.Pricing;

public enum Zone { Local, Regional, Metro, National }

/// <summary>Strategy pattern (Open/Closed): add a new service level by adding a class, not editing a switch.</summary>
public interface IPricingStrategy
{
    ServiceLevel Level { get; }
    decimal BaseCharge(Zone zone);
    /// <summary>Charge per additional 500 g slab after the first slab.</summary>
    decimal PerSlab(Zone zone);
    int EstimatedDays(Zone zone);
}

public sealed class StandardPricing : IPricingStrategy
{
    public ServiceLevel Level => ServiceLevel.Standard;
    public decimal BaseCharge(Zone zone) => zone switch { Zone.Local => 40, Zone.Regional => 55, Zone.Metro => 70, _ => 90 };
    public decimal PerSlab(Zone zone) => zone switch { Zone.Local => 15, Zone.Regional => 22, Zone.Metro => 30, _ => 38 };
    public int EstimatedDays(Zone zone) => zone switch { Zone.Local => 1, Zone.Regional => 3, Zone.Metro => 4, _ => 6 };
}

public sealed class ExpressPricing : IPricingStrategy
{
    public ServiceLevel Level => ServiceLevel.Express;
    public decimal BaseCharge(Zone zone) => zone switch { Zone.Local => 70, Zone.Regional => 95, Zone.Metro => 120, _ => 150 };
    public decimal PerSlab(Zone zone) => zone switch { Zone.Local => 25, Zone.Regional => 35, Zone.Metro => 45, _ => 55 };
    public int EstimatedDays(Zone zone) => zone switch { Zone.Local => 1, Zone.Regional => 2, Zone.Metro => 2, _ => 3 };
}

public sealed class SameDayPricing : IPricingStrategy
{
    public ServiceLevel Level => ServiceLevel.SameDay;
    public decimal BaseCharge(Zone zone) => zone == Zone.Local ? 150 : throw new DomainException("Same-day delivery is only available within the same city.");
    public decimal PerSlab(Zone zone) => 40;
    public int EstimatedDays(Zone zone) => 0;
}

public static class ZoneResolver
{
    /// <summary>Distance bands between origin and destination hubs.</summary>
    public static Zone Resolve(double distanceKm, bool sameState) => distanceKm switch
    {
        < 40 => Zone.Local,
        _ when sameState => Zone.Regional,
        < 1200 => Zone.Metro,
        _ => Zone.National
    };
}
