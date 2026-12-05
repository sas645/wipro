namespace CourierTrack.Shared;

public static class Roles
{
    public const string Customer = "Customer";
    public const string HubStaff = "HubStaff";
    public const string DeliveryAgent = "DeliveryAgent";
    public const string Admin = "Admin";
}

public static class Topics
{
    /// <summary>Service Bus topic every parcel movement is published to.</summary>
    public const string ParcelEvents = "parcel-events";
    public const string TrackingSubscription = "tracking";
    public const string NotificationSubscription = "notification";
    /// <summary>Queue read by the Azure Function that starts the reschedule workflow.</summary>
    public const string DeliveryFailedQueue = "delivery-failed";
}

/// <summary>
/// The asynchronous business event of M2. Published by the Shipment service whenever a parcel is scanned
/// (or a delivery is attempted / rescheduled). Tracking updates its read model + Redis; Notification tells the customer.
/// The event carries everything consumers need, so they never call back into the Shipment service.
/// </summary>
public sealed record ParcelScanned(
    Guid EventId,
    string AwbNumber,
    string EventType,          // PickedUp, HubInbound, HubOutbound, OutForDelivery, Exception, Delivered, DeliveryFailed, Rescheduled, Booked
    string Status,             // shipment status after the event
    string HubCode,
    string HubCity,
    string OriginCode,
    string OriginCity,
    string DestinationCode,
    string DestinationCity,
    string ReceiverName,
    string ReceiverPhone,
    DateTime PromisedDate,
    DateTime? RescheduledFor,
    string? RescheduledSlot,
    string? Detail,
    DateTime OccurredAt);
