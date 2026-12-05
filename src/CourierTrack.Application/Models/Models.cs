using CourierTrack.Domain;

namespace CourierTrack.Application;

public sealed record ParcelInput(string Description, decimal WeightKg, decimal LengthCm, decimal WidthCm, decimal HeightCm);

public sealed record BookShipmentCommand(
    int CustomerId,
    string SenderName, string SenderPhone, string SenderAddress, string SenderPincode,
    string ReceiverName, string ReceiverPhone, string ReceiverAddress, string ReceiverPincode,
    ServiceLevel ServiceLevel,
    decimal DeclaredValue,
    bool IsInsured,
    DateTime PickupDate,
    IReadOnlyList<ParcelInput> Parcels);

public sealed record QuoteRequest(string OriginPincode, string DestinationPincode, ServiceLevel ServiceLevel,
    IReadOnlyList<ParcelInput> Parcels, decimal DeclaredValue, bool IsInsured);

public sealed record PriceBreakdown(
    decimal ChargeableWeightKg,
    string Zone,
    decimal BaseCharge,
    decimal WeightCharge,
    decimal InsuranceCharge,
    decimal FuelSurcharge,
    decimal Gst,
    decimal Total,
    int EstimatedDays);

public sealed record BookingResult(int ShipmentId, string AwbNumber, decimal Price, DateTime PromisedDate);

public sealed record ScanCommand(string AwbNumber, int HubId, ScanType ScanType, int? ScannedById, string? Remarks);

public sealed record ScanResult(string AwbNumber, ShipmentStatus NewStatus, string HubCode, DateTime ScannedAt);

public sealed record AttemptCommand(string AwbNumber, AttemptOutcome Outcome, FailureReason? Reason, int? AgentId, string? Notes);

public sealed record TrackingStep(DateTime At, string Title, string Location, string? Detail, string Kind);

public sealed record TrackingView(
    string AwbNumber,
    ShipmentStatus Status,
    string StatusLabel,
    string OriginCity,
    string OriginCode,
    string DestinationCity,
    string DestinationCode,
    string ReceiverName,
    DateTime BookedAt,
    DateTime PromisedDate,
    DateTime? RescheduledFor,
    DeliverySlot? RescheduledSlot,
    int ProgressPercent,
    IReadOnlyList<TrackingStep> Steps);

public sealed record FailedDeliveryRow(
    string AwbNumber, string ReceiverName, string ReceiverPhone, string HubCode, string HubCity,
    int AttemptNumber, DateTime AttemptedAt, string FailureReason, string? AgentName, string? Notes);

public sealed record TimelineRow(DateTime EventAt, string EventType, string HubCode, string HubCity, string? Remarks);

public sealed record DashboardStats(int TotalShipments, int InTransit, int OutForDelivery, int DeliveredToday, int FailedToday, decimal RevenueThisMonth);

public sealed record HubCsvRow(string Code, string Name, string City, string State, string Pincode, double Latitude, double Longitude);

public sealed record CsvImportResult(int Imported, int Skipped, IReadOnlyList<string> Errors);
