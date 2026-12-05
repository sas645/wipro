using CourierTrack.Application.Services;
using CourierTrack.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourierTrack.Tests;

public class ShipmentServiceTests
{
    [Fact]
    public async Task Booking_creates_shipment_with_valid_awb_price_route_and_parcels()
    {
        using var h = new TestHarness();
        var result = await h.Shipments.BookAsync(h.Booking());

        Assert.True(h.Awb.IsValid(result.AwbNumber));
        var s = await h.Db.Shipments.Include(x => x.Parcels).SingleAsync();
        Assert.Equal(ShipmentStatus.Booked, s.Status);
        Assert.Equal(h.Blr.Id, s.OriginHubId);
        Assert.Equal(h.Del.Id, s.DestinationHubId);
        Assert.NotNull(s.RouteId);
        Assert.True(s.Price > 0);
        Assert.Equal($"{result.AwbNumber}-01", s.Parcels.Single().ParcelNumber);
    }

    [Fact]
    public async Task Booking_raises_status_changed_event()
    {
        using var h = new TestHarness();
        ShipmentStatusChangedEventArgs? raised = null;
        h.Events.StatusChanged += (_, e) => raised = e;

        var result = await h.Shipments.BookAsync(h.Booking());

        Assert.NotNull(raised);
        Assert.Equal(result.AwbNumber, raised!.AwbNumber);
        Assert.Equal(ShipmentStatus.Booked, raised.NewStatus);
    }

    [Fact]
    public async Task Booking_to_an_unserviced_pincode_fails()
    {
        using var h = new TestHarness();
        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Shipments.BookAsync(h.Booking(to: "999999")));
        Assert.Contains("not serviceable", ex.Message);
    }

    [Fact]
    public async Task Booking_with_a_past_pickup_date_fails()
    {
        using var h = new TestHarness();
        await Assert.ThrowsAsync<DomainException>(() => h.Shipments.BookAsync(h.Booking(pickup: h.Clock.UtcNow.AddDays(-2))));
    }

    [Fact]
    public async Task Only_the_owner_can_cancel_and_only_before_pickup()
    {
        using var h = new TestHarness();
        var b = await h.Shipments.BookAsync(h.Booking());

        await Assert.ThrowsAsync<DomainException>(() => h.Shipments.CancelAsync(b.AwbNumber, customerId: 999));

        await h.Scans.ScanAsync(new Application.ScanCommand(b.AwbNumber, h.Blr.Id, ScanType.PickedUp, null, null));
        await Assert.ThrowsAsync<DomainException>(() => h.Shipments.CancelAsync(b.AwbNumber, h.Customer.Id));
    }

    [Fact]
    public async Task Reschedule_after_failed_attempt_sets_date_and_slot()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();
        await h.Deliveries.RecordAttemptAsync(new Application.AttemptCommand(awb, AttemptOutcome.Failed, FailureReason.CustomerUnavailable, null, null), null, null);

        await h.Shipments.RescheduleAsync(awb, h.Clock.UtcNow.AddDays(2), DeliverySlot.Evening);

        var s = await h.Shipments.GetAsync(awb);
        Assert.Equal(ShipmentStatus.Rescheduled, s.Status);
        Assert.Equal(h.Clock.UtcNow.Date.AddDays(2), s.RescheduledFor);
        Assert.Equal(DeliverySlot.Evening, s.RescheduledSlot);
    }

    [Fact]
    public async Task Reschedule_more_than_a_week_ahead_is_rejected()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();
        await h.Deliveries.RecordAttemptAsync(new Application.AttemptCommand(awb, AttemptOutcome.Failed, FailureReason.PremisesClosed, null, null), null, null);

        await Assert.ThrowsAsync<DomainException>(() => h.Shipments.RescheduleAsync(awb, h.Clock.UtcNow.AddDays(10), DeliverySlot.Morning));
    }
}
