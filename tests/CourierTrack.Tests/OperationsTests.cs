using System.Text;
using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourierTrack.Tests;

public class ScanAndDeliveryTests
{
    [Fact]
    public async Task Inbound_scan_moves_shipment_to_hub_and_logs_one_event_per_parcel()
    {
        using var h = new TestHarness();
        var b = await h.Shipments.BookAsync(h.Booking());

        var result = await h.Scans.ScanAsync(new ScanCommand(b.AwbNumber, h.Hyd.Id, ScanType.HubInbound, null, "Sorted"));

        Assert.Equal(ShipmentStatus.AtHub, result.NewStatus);
        Assert.Equal("HYD-01", result.HubCode);
        Assert.Equal(1, await h.Db.ScanEvents.CountAsync());
        Assert.Equal(h.Hyd.Id, (await h.Db.Shipments.SingleAsync()).CurrentHubId);
    }

    [Fact]
    public async Task Out_for_delivery_can_only_be_scanned_at_destination_hub()
    {
        using var h = new TestHarness();
        var b = await h.Shipments.BookAsync(h.Booking());

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Scans.ScanAsync(new ScanCommand(b.AwbNumber, h.Hyd.Id, ScanType.OutForDelivery, null, null)));
        Assert.Contains("destination hub", ex.Message);
    }

    [Fact]
    public async Task Scanning_unknown_awb_throws_not_found()
        => await Assert.ThrowsAsync<NotFoundException>(async () =>
        {
            using var h = new TestHarness();
            await h.Scans.ScanAsync(new ScanCommand("CT1234567891", h.Blr.Id, ScanType.HubInbound, null, null));
        });

    [Fact]
    public async Task Successful_attempt_delivers_and_stores_proof_photo()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();

        await using var photo = new MemoryStream([1, 2, 3]);
        var attempt = await h.Deliveries.RecordAttemptAsync(new AttemptCommand(awb, AttemptOutcome.Delivered, null, null, "Handed over"), photo, "pod.jpg");

        Assert.Equal(ShipmentStatus.Delivered, (await h.Shipments.GetAsync(awb)).Status);
        Assert.Equal($"/uploads/{awb}-1.jpg", attempt.ProofPhotoUrl);
        Assert.Single(h.Storage.Saved);
    }

    [Fact]
    public async Task Third_failed_attempt_returns_parcel_to_origin()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();

        for (var i = 0; i < Domain.Entities.Shipment.MaxDeliveryAttempts; i++)
        {
            if (i > 0) await h.Scans.ScanAsync(new ScanCommand(awb, h.Del.Id, ScanType.OutForDelivery, null, null));
            await h.Deliveries.RecordAttemptAsync(new AttemptCommand(awb, AttemptOutcome.Failed, FailureReason.CustomerUnavailable, null, null), null, null);
        }

        Assert.Equal(ShipmentStatus.ReturnedToOrigin, (await h.Shipments.GetAsync(awb)).Status);
    }

    [Fact]
    public async Task Failed_attempt_without_reason_is_rejected()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            h.Deliveries.RecordAttemptAsync(new AttemptCommand(awb, AttemptOutcome.Failed, null, null, null), null, null));
    }
}

public class TrackingAndUtilityTests
{
    [Fact]
    public async Task Tracking_returns_timeline_newest_first_with_masked_receiver()
    {
        using var h = new TestHarness();
        var awb = await h.OutForDeliveryAsync();

        var view = await h.Tracking.TrackAsync(awb.ToLowerInvariant());

        Assert.NotNull(view);
        Assert.Equal(ShipmentStatus.OutForDelivery, view!.Status);
        Assert.Equal("Rohit V.", view.ReceiverName);
        Assert.Equal("BLR", view.OriginCode);
        Assert.Equal("Out for delivery", view.Steps.First().Title);
        Assert.Equal("Shipment booked", view.Steps.Last().Title);
    }

    [Fact]
    public async Task Tracking_rejects_malformed_awb_without_hitting_database()
    {
        using var h = new TestHarness();
        Assert.Null(await h.Tracking.TrackAsync("CT0000000001"));   // wrong check digit
        Assert.Null(await h.Tracking.TrackAsync("hello"));
    }

    [Fact]
    public void Awb_generator_produces_valid_numbers_and_catches_typos()
    {
        var gen = new AwbGenerator();
        for (var i = 0; i < 200; i++)
        {
            var awb = gen.Next();
            Assert.Matches(AwbGenerator.Pattern, awb);
            Assert.True(gen.IsValid(awb));
            var typo = awb[..11] + (char)('0' + ((awb[11] - '0' + 1) % 10));
            Assert.False(gen.IsValid(typo));
        }
    }

    [Fact]
    public async Task Csv_round_trip_handles_quotes_and_blocks_formula_injection()
    {
        var csv = new CsvService();
        var bytes = csv.Write(new[] { ("Acme, Inc", "=HYPERLINK(\"x\")") },
            new CsvColumn<(string, string)>("Name", r => r.Item1),
            new CsvColumn<(string, string)>("Note", r => r.Item2));

        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        Assert.Contains("\"Acme, Inc\"", text);
        Assert.Contains("'=HYPERLINK", text);

        var rows = await csv.ReadAsync(new MemoryStream(bytes), (cols, _) => cols, default);
        Assert.Equal("Acme, Inc", rows.Single()[0]);
    }

    [Fact]
    public async Task Hub_csv_import_adds_new_hubs_and_reports_bad_rows()
    {
        using var h = new TestHarness();
        var csv = "Code,Name,City,State,Pincode,Latitude,Longitude\n" +
                  "JAI-01,Jaipur Hub,Jaipur,Rajasthan,302001,26.91,75.78\n" +
                  "BLR-01,Duplicate,Bengaluru,Karnataka,560001,12.97,77.59\n" +
                  "BAD-01,Broken,Nowhere,None,12AB,x,y\n";

        var result = await h.Hubs.ImportCsvAsync(new MemoryStream(Encoding.UTF8.GetBytes(csv)));

        Assert.Equal(1, result.Imported);
        Assert.Single(result.Errors);
        Assert.NotNull(await h.Hubs.FindServingAsync("302017"));
    }
}
