using CourierTrack.Domain;

namespace CourierTrack.Application.Services;

public sealed class ShipmentStatusChangedEventArgs(string awb, ShipmentStatus newStatus, string? hubCode, DateTime at) : EventArgs
{
    public string AwbNumber { get; } = awb;
    public ShipmentStatus NewStatus { get; } = newStatus;
    public string? HubCode { get; } = hubCode;
    public DateTime At { get; } = at;
}

/// <summary>
/// In-process event hub (C# events + delegates). Services raise <see cref="StatusChanged"/>; any number of
/// listeners (audit log, notifications, cache invalidation) subscribe without the services knowing about them.
/// In M2 the same idea becomes the ParcelScanned message on Azure Service Bus.
/// </summary>
public interface IShipmentEvents
{
    event EventHandler<ShipmentStatusChangedEventArgs>? StatusChanged;
    void Raise(ShipmentStatusChangedEventArgs args);
}

public sealed class ShipmentEvents : IShipmentEvents
{
    public event EventHandler<ShipmentStatusChangedEventArgs>? StatusChanged;

    public void Raise(ShipmentStatusChangedEventArgs args) => StatusChanged?.Invoke(this, args);
}
