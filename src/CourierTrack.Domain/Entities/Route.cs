namespace CourierTrack.Domain.Entities;

/// <summary>A linehaul route. Many-to-many with <see cref="Hub"/> through the ordered <see cref="RouteStop"/> join entity.</summary>
public class Route : Entity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int TransitDays { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<RouteStop> Stops { get; set; } = new List<RouteStop>();
    public ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();
}

/// <summary>Join entity (Route &lt;-&gt; Hub) with payload: the stop order.</summary>
public class RouteStop
{
    public int RouteId { get; set; }
    public Route Route { get; set; } = null!;
    public int HubId { get; set; }
    public Hub Hub { get; set; } = null!;
    public int Sequence { get; set; }
}
