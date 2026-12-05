using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Pricing;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using CourierTrack.Infrastructure.Data;
using CourierTrack.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace CourierTrack.Tests;

public sealed class FixedClock(DateTime now) : IClock
{
    public DateTime UtcNow { get; set; } = now;
}

public sealed class FakeStorage : IFileStorage
{
    public List<string> Saved { get; } = [];
    public Task<string> SaveAsync(string fileName, Stream content, string contentType, CancellationToken ct = default)
    {
        Saved.Add(fileName);
        return Task.FromResult("/uploads/" + fileName);
    }
}

/// <summary>
/// Builds the real service graph on top of EF Core InMemory, with a small fixed network:
/// BLR-01 (560001) -> HYD-01 (500001) -> DEL-01 (110001) on one route, and MYS-01 (570001) in Karnataka.
/// </summary>
public sealed class TestHarness : IDisposable
{
    public CourierDbContext Db { get; }
    public FixedClock Clock { get; } = new(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
    public ShipmentEvents Events { get; } = new();
    public FakeStorage Storage { get; } = new();
    public AwbGenerator Awb { get; } = new();
    public PricingService Pricing { get; }
    public ShipmentService Shipments { get; }
    public ScanService Scans { get; }
    public DeliveryService Deliveries { get; }
    public TrackingService Tracking { get; }
    public HubService Hubs { get; }
    public AppUser Customer { get; }
    public Hub Blr { get; }
    public Hub Hyd { get; }
    public Hub Del { get; }
    public Hub Mys { get; }

    public TestHarness()
    {
        Db = new CourierDbContext(new DbContextOptionsBuilder<CourierDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        Blr = new Hub { Code = "BLR-01", Name = "Bengaluru", City = "Bengaluru", State = "Karnataka", Pincode = "560001", Latitude = 12.9716, Longitude = 77.5946 };
        Mys = new Hub { Code = "MYS-01", Name = "Mysuru", City = "Mysuru", State = "Karnataka", Pincode = "570001", Latitude = 12.2958, Longitude = 76.6394 };
        Hyd = new Hub { Code = "HYD-01", Name = "Hyderabad", City = "Hyderabad", State = "Telangana", Pincode = "500001", Latitude = 17.3850, Longitude = 78.4867 };
        Del = new Hub { Code = "DEL-01", Name = "Delhi", City = "New Delhi", State = "Delhi", Pincode = "110001", Latitude = 28.6139, Longitude = 77.2090 };
        Db.Hubs.AddRange(Blr, Mys, Hyd, Del);
        Customer = new AppUser { FullName = "Test Customer", Email = "c@test.dev", Role = UserRole.Customer, PasswordHash = "x" };
        Db.Users.Add(Customer);
        Db.SaveChanges();

        var route = new Route { Code = "R-N", Name = "North", TransitDays = 4 };
        route.Stops.Add(new RouteStop { HubId = Blr.Id, Sequence = 1 });
        route.Stops.Add(new RouteStop { HubId = Hyd.Id, Sequence = 2 });
        route.Stops.Add(new RouteStop { HubId = Del.Id, Sequence = 3 });
        Db.Routes.Add(route);
        Db.SaveChanges();

        var shipmentRepo = new ShipmentRepository(Db);
        var hubRepo = new HubRepository(Db);
        Pricing = new PricingService([new StandardPricing(), new ExpressPricing(), new SameDayPricing()], hubRepo);
        Shipments = new ShipmentService(shipmentRepo, hubRepo, Pricing, Awb, Db, Events, Clock, NullLogger<ShipmentService>.Instance);
        Scans = new ScanService(shipmentRepo, new Repository<ScanEvent>(Db), hubRepo, Db, Events, Clock, NullLogger<ScanService>.Instance);
        Deliveries = new DeliveryService(shipmentRepo, Db, Storage, Events, Clock);
        Tracking = new TrackingService(shipmentRepo, Awb);
        Hubs = new HubService(hubRepo, Db, new CsvService());
    }

    public Application.BookShipmentCommand Booking(
        string from = "560001", string to = "110001", ServiceLevel level = ServiceLevel.Standard, decimal kg = 2m, DateTime? pickup = null) => new(
        Customer.Id, "Asha Rao", "9876500001", "12 MG Road, Bengaluru", from,
        "Rohit Verma", "9876500002", "45 Park Street, Delhi", to,
        level, 1000, false, pickup ?? Clock.UtcNow.Date.AddDays(1),
        [new Application.ParcelInput("Books", kg, 20, 15, 10)]);

    /// <summary>Books a shipment and drives it to out-for-delivery at Delhi.</summary>
    public async Task<string> OutForDeliveryAsync()
    {
        var booking = await Shipments.BookAsync(Booking());
        foreach (var (type, hub) in new[] { (ScanType.PickedUp, Blr), (ScanType.HubInbound, Blr), (ScanType.HubOutbound, Blr), (ScanType.HubInbound, Del), (ScanType.OutForDelivery, Del) })
            await Scans.ScanAsync(new Application.ScanCommand(booking.AwbNumber, hub.Id, type, null, null));
        return booking.AwbNumber;
    }

    public void Dispose() => Db.Dispose();
}
