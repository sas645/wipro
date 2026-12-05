using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CourierTrack.Infrastructure.Data;

/// <summary>
/// Seeds a realistic demo network: 10 hubs, 5 routes, one user per role and shipments in every state.
/// Shipments are driven through the real domain methods, so the seed data obeys the same rules as live data.
/// </summary>
public sealed class DbSeeder(CourierDbContext db, IPasswordService passwords, IPricingService pricing, IAwbGenerator awb, ILogger<DbSeeder> logger)
{
    public const string DemoPassword = "Courier@123";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Hubs.AnyAsync(ct)) return;
        logger.LogInformation("Seeding demo data");

        var hubs = new[]
        {
            Hub("BLR-01", "Bengaluru Central Hub", "Bengaluru", "Karnataka", "560001", 12.9716, 77.5946),
            Hub("MYS-01", "Mysuru Hub", "Mysuru", "Karnataka", "570001", 12.2958, 76.6394),
            Hub("MAA-01", "Chennai Gateway", "Chennai", "Tamil Nadu", "600001", 13.0827, 80.2707),
            Hub("CBE-01", "Coimbatore Hub", "Coimbatore", "Tamil Nadu", "641001", 11.0168, 76.9558),
            Hub("HYD-01", "Hyderabad Sort Centre", "Hyderabad", "Telangana", "500001", 17.3850, 78.4867),
            Hub("BOM-01", "Mumbai Air Hub", "Mumbai", "Maharashtra", "400001", 19.0760, 72.8777),
            Hub("PNQ-01", "Pune Hub", "Pune", "Maharashtra", "411001", 18.5204, 73.8567),
            Hub("DEL-01", "Delhi NCR Mega Hub", "New Delhi", "Delhi", "110001", 28.6139, 77.2090),
            Hub("CCU-01", "Kolkata Hub", "Kolkata", "West Bengal", "700001", 22.5726, 88.3639),
            Hub("AMD-01", "Ahmedabad Hub", "Ahmedabad", "Gujarat", "380001", 23.0225, 72.5714),
        };
        db.Hubs.AddRange(hubs);
        await db.SaveChangesAsync(ct);
        Hub H(string code) => hubs.First(h => h.Code == code);

        db.Routes.AddRange(
            Route("R-SOUTH", "Chennai – Bengaluru – Mysuru", 2, H("MAA-01"), H("BLR-01"), H("MYS-01")),
            Route("R-WEST", "Bengaluru – Pune – Mumbai – Ahmedabad", 3, H("BLR-01"), H("PNQ-01"), H("BOM-01"), H("AMD-01")),
            Route("R-NORTH", "Bengaluru – Hyderabad – Delhi", 4, H("BLR-01"), H("HYD-01"), H("DEL-01")),
            Route("R-EAST", "Chennai – Kolkata", 4, H("MAA-01"), H("CCU-01")),
            Route("R-KONGU", "Coimbatore – Bengaluru – Hyderabad", 2, H("CBE-01"), H("BLR-01"), H("HYD-01")));

        var hash = passwords.Hash(DemoPassword);
        var admin = User("Meera Iyer", "admin@couriertrack.dev", UserRole.Admin, hash);
        var staff = User("Ravi Kumar", "hub@couriertrack.dev", UserRole.HubStaff, hash, H("BLR-01").Id);
        var staffDel = User("Pooja Sharma", "hub.delhi@couriertrack.dev", UserRole.HubStaff, hash, H("DEL-01").Id);
        var agent = User("Arjun Singh", "agent@couriertrack.dev", UserRole.DeliveryAgent, hash, H("DEL-01").Id);
        var agentBlr = User("Kiran Gowda", "agent.blr@couriertrack.dev", UserRole.DeliveryAgent, hash, H("BLR-01").Id);
        var customer = User("Ananya Rao", "customer@couriertrack.dev", UserRole.Customer, hash);
        var customer2 = User("Vikram Mehta", "vikram@couriertrack.dev", UserRole.Customer, hash);
        db.Users.AddRange(admin, staff, staffDel, agent, agentBlr, customer, customer2);
        await db.SaveChangesAsync(ct);

        var now = DateTime.UtcNow;
        var plans = new (AppUser cust, string from, string to, ServiceLevel lvl, decimal kg, string target, int daysAgo, string receiver)[]
        {
            (customer, "BLR-01", "DEL-01", ServiceLevel.Express, 2.4m, "delivered", 6, "Rohit Verma"),
            (customer, "BLR-01", "DEL-01", ServiceLevel.Standard, 5.0m, "failed", 4, "Sneha Kapoor"),
            (customer, "BLR-01", "DEL-01", ServiceLevel.Standard, 1.2m, "ofd", 3, "Imran Qureshi"),
            (customer, "BLR-01", "HYD-01", ServiceLevel.Express, 0.8m, "athub", 1, "Lakshmi Narayan"),
            (customer, "BLR-01", "BOM-01", ServiceLevel.Standard, 3.5m, "intransit", 2, "Farah Khan"),
            (customer, "MAA-01", "MYS-01", ServiceLevel.Standard, 7.2m, "pickedup", 1, "Deepak Hegde"),
            (customer, "BLR-01", "BLR-01", ServiceLevel.SameDay, 0.5m, "booked", 0, "Nikhil Rao"),
            (customer2, "BLR-01", "DEL-01", ServiceLevel.Standard, 2.0m, "failed2", 5, "Aditi Joshi"),
            (customer2, "MAA-01", "CCU-01", ServiceLevel.Express, 4.1m, "delivered", 5, "Sourav Das"),
            (customer2, "CBE-01", "HYD-01", ServiceLevel.Standard, 9.0m, "intransit", 2, "Harini Reddy"),
            (customer2, "BLR-01", "PNQ-01", ServiceLevel.Express, 1.0m, "rescheduled", 4, "Siddharth Kulkarni"),
            (customer2, "BLR-01", "DEL-01", ServiceLevel.Standard, 6.4m, "returned", 9, "Manpreet Gill"),
        };

        foreach (var p in plans)
        {
            var origin = H(p.from);
            var dest = H(p.to);
            var parcel = new Application.ParcelInput("Consumer goods", p.kg, 30, 20, 15);
            var quote = pricing.Calculate(origin, dest, p.lvl, [parcel], 2500, p.kg > 3);
            var booked = now.AddDays(-p.daysAgo).AddHours(-3);
            var code = awb.Next();
            var s = new Shipment
            {
                AwbNumber = code, CustomerId = p.cust.Id,
                SenderName = p.cust.FullName, SenderPhone = "9876500001", SenderAddress = "12, MG Road", SenderPincode = origin.Pincode,
                ReceiverName = p.receiver, ReceiverPhone = $"98{Random.Shared.Next(10000000, 99999999)}", ReceiverAddress = "45, Park Street", ReceiverPincode = dest.Pincode,
                OriginHubId = origin.Id, DestinationHubId = dest.Id, CurrentHubId = origin.Id, ServiceLevel = p.lvl,
                DeclaredValue = 2500, IsInsured = p.kg > 3, ChargeableWeightKg = quote.ChargeableWeightKg, Price = quote.Total,
                PickupDate = booked.Date, PromisedDate = booked.Date.AddDays(quote.EstimatedDays + 1), CreatedAt = booked
            };
            s.Parcels.Add(new Parcel { ParcelNumber = $"{code}-01", Description = "Consumer goods", WeightKg = p.kg, LengthCm = 30, WidthCm = 20, HeightCm = 15 });
            db.Shipments.Add(s);
            await db.SaveChangesAsync(ct);

            var t = booked;
            void Scan(ScanType type, Hub hub, string? remark = null)
            {
                t = t.AddHours(type == ScanType.HubOutbound ? 2 : 9);
                s.ApplyScan(type, hub.Id);
                db.ScanEvents.Add(new ScanEvent { ParcelId = s.Parcels.First().Id, HubId = hub.Id, ScanType = type, ScannedAt = t, ScannedById = staff.Id, Remarks = remark });
            }
            void Attempt(AttemptOutcome o, FailureReason? r, string? notes)
            {
                t = t.AddHours(5);
                s.RecordAttempt(o, r, agent.Id, notes, t);
            }

            if (p.target == "booked") continue;
            Scan(ScanType.PickedUp, origin, "Picked up by field executive");
            if (p.target == "pickedup") { await db.SaveChangesAsync(ct); continue; }
            Scan(ScanType.HubInbound, origin, "Sorted at origin");
            Scan(ScanType.HubOutbound, origin, "Line-haul departed");
            if (p.target == "intransit") { await db.SaveChangesAsync(ct); continue; }
            Scan(ScanType.HubInbound, dest, "Received at destination hub");
            if (p.target == "athub") { await db.SaveChangesAsync(ct); continue; }
            Scan(ScanType.OutForDelivery, dest, "Assigned to delivery agent");
            switch (p.target)
            {
                case "delivered": Attempt(AttemptOutcome.Delivered, null, "Handed over to receiver"); break;
                case "failed": Attempt(AttemptOutcome.Failed, FailureReason.CustomerUnavailable, "Door locked, phone not reachable"); break;
                case "failed2":
                    Attempt(AttemptOutcome.Failed, FailureReason.AddressIncorrect, "Building number not found");
                    Scan(ScanType.OutForDelivery, dest, "Re-attempt");
                    Attempt(AttemptOutcome.Failed, FailureReason.PremisesClosed, "Office closed on Saturday");
                    break;
                case "rescheduled":
                    Attempt(AttemptOutcome.Failed, FailureReason.CustomerUnavailable, "Customer requested evening delivery");
                    s.Reschedule(now.Date.AddDays(2), DeliverySlot.Evening, now);
                    break;
                case "returned":
                    Attempt(AttemptOutcome.Failed, FailureReason.CustomerUnavailable, null);
                    Scan(ScanType.OutForDelivery, dest); Attempt(AttemptOutcome.Failed, FailureReason.RefusedByCustomer, "Receiver refused parcel");
                    Scan(ScanType.OutForDelivery, dest); Attempt(AttemptOutcome.Failed, FailureReason.RefusedByCustomer, "Refused again – RTO initiated");
                    break;
            }
            await db.SaveChangesAsync(ct);
        }
    }

    private static Hub Hub(string code, string name, string city, string state, string pin, double lat, double lng)
        => new() { Code = code, Name = name, City = city, State = state, Pincode = pin, Latitude = lat, Longitude = lng };

    private static Route Route(string code, string name, int days, params Hub[] stops)
    {
        var r = new Route { Code = code, Name = name, TransitDays = days };
        for (var i = 0; i < stops.Length; i++) r.Stops.Add(new RouteStop { HubId = stops[i].Id, Sequence = i + 1 });
        return r;
    }

    private static AppUser User(string name, string email, UserRole role, string hash, int? hubId = null)
        => new() { FullName = name, Email = email, Role = role, PasswordHash = hash, Phone = "9876543210", HubId = hubId };
}
