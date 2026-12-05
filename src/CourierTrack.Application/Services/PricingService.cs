using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Pricing;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;

namespace CourierTrack.Application.Services;

public interface IPricingService
{
    Task<PriceBreakdown> QuoteAsync(QuoteRequest request, CancellationToken ct = default);
    PriceBreakdown Calculate(Hub origin, Hub destination, ServiceLevel level, IEnumerable<ParcelInput> parcels, decimal declaredValue, bool insured);
}

/// <summary>
/// Weight-based pricing. Chargeable weight = max(actual, volumetric) per parcel, rounded up to 0.5 kg slabs.
/// The tariff itself is delegated to an <see cref="IPricingStrategy"/> chosen by service level.
/// </summary>
public sealed class PricingService(IEnumerable<IPricingStrategy> strategies, IHubRepository hubs) : IPricingService
{
    public const decimal SlabKg = 0.5m;
    public const decimal FuelSurchargeRate = 0.12m;
    public const decimal GstRate = 0.18m;
    public const decimal InsuranceRate = 0.015m;
    public const decimal MinInsurance = 50m;

    private readonly Dictionary<ServiceLevel, IPricingStrategy> _strategies = strategies.ToDictionary(s => s.Level);

    public async Task<PriceBreakdown> QuoteAsync(QuoteRequest request, CancellationToken ct = default)
    {
        var origin = await hubs.FindServingPincodeAsync(request.OriginPincode, ct)
                     ?? throw new DomainException($"We do not service pickup pincode {request.OriginPincode} yet.");
        var destination = await hubs.FindServingPincodeAsync(request.DestinationPincode, ct)
                          ?? throw new DomainException($"We do not deliver to pincode {request.DestinationPincode} yet.");
        return Calculate(origin, destination, request.ServiceLevel, request.Parcels, request.DeclaredValue, request.IsInsured);
    }

    public PriceBreakdown Calculate(Hub origin, Hub destination, ServiceLevel level, IEnumerable<ParcelInput> parcels, decimal declaredValue, bool insured)
    {
        var list = parcels.ToList();
        if (list.Count == 0) throw new DomainException("At least one parcel is required.");
        if (!_strategies.TryGetValue(level, out var strategy)) throw new DomainException($"Service level {level} is not offered.");

        var chargeable = list.Sum(p => RoundToSlab(Math.Max(p.WeightKg, Volumetric(p))));
        var zone = ZoneResolver.Resolve(origin.DistanceTo(destination), string.Equals(origin.State, destination.State, StringComparison.OrdinalIgnoreCase));

        var slabs = (int)(chargeable / SlabKg);
        var baseCharge = strategy.BaseCharge(zone);
        var weightCharge = Math.Max(0, slabs - 1) * strategy.PerSlab(zone);
        var insurance = insured ? Math.Max(MinInsurance, Math.Round(declaredValue * InsuranceRate, 2)) : 0m;
        var fuel = Math.Round((baseCharge + weightCharge) * FuelSurchargeRate, 2);
        var subtotal = baseCharge + weightCharge + insurance + fuel;
        var gst = Math.Round(subtotal * GstRate, 2);

        return new PriceBreakdown(chargeable, zone.ToString(), baseCharge, weightCharge, insurance, fuel, gst,
            Math.Round(subtotal + gst, 2), strategy.EstimatedDays(zone));
    }

    internal static decimal Volumetric(ParcelInput p) => p.LengthCm * p.WidthCm * p.HeightCm / 5000m;

    internal static decimal RoundToSlab(decimal kg) => Math.Max(SlabKg, Math.Ceiling(kg / SlabKg) * SlabKg);
}
