using CourierTrack.Application;
using CourierTrack.Application.Pricing;
using CourierTrack.Application.Services;
using CourierTrack.Domain;

namespace CourierTrack.Tests;

public class PricingServiceTests
{
    [Fact]
    public void Uses_volumetric_weight_when_it_is_higher_than_actual()
    {
        using var h = new TestHarness();
        // 50 x 40 x 30 / 5000 = 12 kg volumetric vs 1 kg actual
        var q = h.Pricing.Calculate(h.Blr, h.Del, ServiceLevel.Standard, [new ParcelInput("Pillow", 1, 50, 40, 30)], 0, false);
        Assert.Equal(12m, q.ChargeableWeightKg);
    }

    [Theory]
    [InlineData(0.1, 0.5)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.51, 1.0)]
    [InlineData(2.26, 2.5)]
    public void Rounds_weight_up_to_the_next_half_kilo_slab(decimal kg, decimal expected)
        => Assert.Equal(expected, PricingService.RoundToSlab(kg));

    [Fact]
    public void Same_day_between_cities_is_rejected()
    {
        using var h = new TestHarness();
        var ex = Assert.Throws<DomainException>(() =>
            h.Pricing.Calculate(h.Blr, h.Del, ServiceLevel.SameDay, [new ParcelInput("Doc", .5m, 10, 10, 1)], 0, false));
        Assert.Contains("same city", ex.Message);
    }

    [Fact]
    public void Insurance_has_a_minimum_charge()
    {
        using var h = new TestHarness();
        var q = h.Pricing.Calculate(h.Blr, h.Blr, ServiceLevel.Standard, [new ParcelInput("Doc", .5m, 10, 10, 1)], 1000, true);
        Assert.Equal(PricingService.MinInsurance, q.InsuranceCharge); // 1.5% of 1000 = 15 < 50
    }

    [Fact]
    public void Total_adds_fuel_surcharge_and_gst_on_top_of_tariff()
    {
        using var h = new TestHarness();
        var q = h.Pricing.Calculate(h.Blr, h.Blr, ServiceLevel.Standard, [new ParcelInput("Doc", 1m, 10, 10, 1)], 0, false);

        // Local standard: base 40 + one extra slab 15 = 55; fuel 12% = 6.60; GST 18% of 61.60 = 11.09
        Assert.Equal("Local", q.Zone);
        Assert.Equal(40m, q.BaseCharge);
        Assert.Equal(15m, q.WeightCharge);
        Assert.Equal(6.60m, q.FuelSurcharge);
        Assert.Equal(11.09m, q.Gst);
        Assert.Equal(72.69m, q.Total);
    }

    [Theory]
    [InlineData(10, false, Zone.Local)]
    [InlineData(140, true, Zone.Regional)]
    [InlineData(600, false, Zone.Metro)]
    [InlineData(1700, false, Zone.National)]
    public void Resolves_zone_from_distance_and_state(double km, bool sameState, Zone expected)
        => Assert.Equal(expected, ZoneResolver.Resolve(km, sameState));

    [Fact]
    public void Express_is_dearer_and_faster_than_standard()
    {
        using var h = new TestHarness();
        var parcels = new[] { new ParcelInput("Box", 3, 30, 20, 15) };
        var std = h.Pricing.Calculate(h.Blr, h.Del, ServiceLevel.Standard, parcels, 0, false);
        var exp = h.Pricing.Calculate(h.Blr, h.Del, ServiceLevel.Express, parcels, 0, false);
        Assert.True(exp.Total > std.Total);
        Assert.True(exp.EstimatedDays < std.EstimatedDays);
    }
}
