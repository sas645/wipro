namespace CourierTrack.Domain;

public enum UserRole
{
    Customer = 1,
    HubStaff = 2,
    DeliveryAgent = 3,
    Admin = 4
}

public enum ServiceLevel
{
    Standard = 1,
    Express = 2,
    SameDay = 3
}

public enum ShipmentStatus
{
    Booked = 1,
    PickedUp = 2,
    InTransit = 3,
    AtHub = 4,
    OutForDelivery = 5,
    Delivered = 6,
    DeliveryFailed = 7,
    Rescheduled = 8,
    ReturnedToOrigin = 9,
    Cancelled = 10
}

public enum ScanType
{
    PickedUp = 1,
    HubInbound = 2,
    HubOutbound = 3,
    OutForDelivery = 4,
    Exception = 5
}

public enum AttemptOutcome
{
    Delivered = 1,
    Failed = 2
}

public enum FailureReason
{
    CustomerUnavailable = 1,
    AddressIncorrect = 2,
    RefusedByCustomer = 3,
    PremisesClosed = 4,
    PaymentIssue = 5,
    Other = 99
}

public enum DeliverySlot
{
    Morning = 1,   // 09:00 - 12:00
    Afternoon = 2, // 12:00 - 16:00
    Evening = 3    // 16:00 - 20:00
}
