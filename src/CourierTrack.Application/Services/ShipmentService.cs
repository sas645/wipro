using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CourierTrack.Application.Services;

public interface IShipmentService
{
    Task<BookingResult> BookAsync(BookShipmentCommand command, CancellationToken ct = default);
    Task<IReadOnlyList<Shipment>> ListForCustomerAsync(int customerId, CancellationToken ct = default);
    Task<IReadOnlyList<Shipment>> SearchAsync(string? term, ShipmentStatus? status, int? hubId, CancellationToken ct = default);
    Task<Shipment> GetAsync(string awb, CancellationToken ct = default);
    Task CancelAsync(string awb, int customerId, CancellationToken ct = default);
    Task RescheduleAsync(string awb, DateTime date, DeliverySlot slot, CancellationToken ct = default);
}

public sealed class ShipmentService(
    IShipmentRepository shipments,
    IHubRepository hubs,
    IPricingService pricing,
    IAwbGenerator awbGenerator,
    IUnitOfWork uow,
    IShipmentEvents events,
    IClock clock,
    ILogger<ShipmentService> logger) : IShipmentService
{
    public async Task<BookingResult> BookAsync(BookShipmentCommand c, CancellationToken ct = default)
    {
        if (c.PickupDate.Date < clock.UtcNow.Date)
            throw new DomainException("Pickup date cannot be in the past.");

        var origin = await hubs.FindServingPincodeAsync(c.SenderPincode, ct)
                     ?? throw new DomainException($"Pickup pincode {c.SenderPincode} is not serviceable.");
        var destination = await hubs.FindServingPincodeAsync(c.ReceiverPincode, ct)
                          ?? throw new DomainException($"Delivery pincode {c.ReceiverPincode} is not serviceable.");

        var quote = pricing.Calculate(origin, destination, c.ServiceLevel, c.Parcels, c.DeclaredValue, c.IsInsured);
        var route = await hubs.FindRouteAsync(origin.Id, destination.Id, ct);

        var awb = await NewUniqueAwbAsync(ct);
        var shipment = new Shipment
        {
            AwbNumber = awb,
            CustomerId = c.CustomerId,
            SenderName = c.SenderName.Trim(),
            SenderPhone = c.SenderPhone.Trim(),
            SenderAddress = c.SenderAddress.Trim(),
            SenderPincode = c.SenderPincode.Trim(),
            ReceiverName = c.ReceiverName.Trim(),
            ReceiverPhone = c.ReceiverPhone.Trim(),
            ReceiverAddress = c.ReceiverAddress.Trim(),
            ReceiverPincode = c.ReceiverPincode.Trim(),
            OriginHubId = origin.Id,
            DestinationHubId = destination.Id,
            CurrentHubId = origin.Id,
            RouteId = route?.Id,
            ServiceLevel = c.ServiceLevel,
            DeclaredValue = c.DeclaredValue,
            IsInsured = c.IsInsured,
            ChargeableWeightKg = quote.ChargeableWeightKg,
            Price = quote.Total,
            PickupDate = c.PickupDate.Date,
            PromisedDate = c.PickupDate.Date.AddDays(Math.Max(quote.EstimatedDays, route?.TransitDays ?? 0)),
            CreatedAt = clock.UtcNow
        };

        var i = 1;
        foreach (var p in c.Parcels)
        {
            shipment.Parcels.Add(new Parcel
            {
                ParcelNumber = $"{awb}-{i++:00}",
                Description = p.Description,
                WeightKg = p.WeightKg,
                LengthCm = p.LengthCm,
                WidthCm = p.WidthCm,
                HeightCm = p.HeightCm
            });
        }

        await shipments.AddAsync(shipment, ct);
        await uow.SaveChangesAsync(ct);

        logger.LogInformation("Shipment {Awb} booked by customer {CustomerId} for {Price}", awb, c.CustomerId, quote.Total);
        events.Raise(new ShipmentStatusChangedEventArgs(awb, ShipmentStatus.Booked, origin.Code, clock.UtcNow));

        return new BookingResult(shipment.Id, awb, quote.Total, shipment.PromisedDate);
    }

    public Task<IReadOnlyList<Shipment>> ListForCustomerAsync(int customerId, CancellationToken ct = default)
        => shipments.ListForCustomerAsync(customerId, ct);

    public Task<IReadOnlyList<Shipment>> SearchAsync(string? term, ShipmentStatus? status, int? hubId, CancellationToken ct = default)
        => shipments.SearchAsync(term?.Trim(), status, hubId, 50, ct);

    public async Task<Shipment> GetAsync(string awb, CancellationToken ct = default)
        => await shipments.GetByAwbAsync(Normalize(awb), true, ct) ?? throw new NotFoundException("Shipment", awb);

    public async Task CancelAsync(string awb, int customerId, CancellationToken ct = default)
    {
        var shipment = await GetAsync(awb, ct);
        if (shipment.CustomerId != customerId) throw new DomainException("You can only cancel your own shipments.");
        shipment.Cancel();
        await uow.SaveChangesAsync(ct);
        events.Raise(new ShipmentStatusChangedEventArgs(shipment.AwbNumber, shipment.Status, null, clock.UtcNow));
    }

    public async Task RescheduleAsync(string awb, DateTime date, DeliverySlot slot, CancellationToken ct = default)
    {
        var shipment = await GetAsync(awb, ct);
        shipment.Reschedule(date, slot, clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        events.Raise(new ShipmentStatusChangedEventArgs(shipment.AwbNumber, shipment.Status, null, clock.UtcNow));
    }

    private async Task<string> NewUniqueAwbAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var awb = awbGenerator.Next();
            if (!await shipments.AwbExistsAsync(awb, ct)) return awb;
        }
        throw new DomainException("Could not allocate an AWB number, please retry.");
    }

    internal static string Normalize(string awb) => (awb ?? string.Empty).Trim().ToUpperInvariant();
}
