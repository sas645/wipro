namespace CourierTrack.Domain.Entities;

/// <summary>Base type for all aggregate roots and entities. Used as the generic constraint for repositories.</summary>
public abstract class Entity
{
    public int Id { get; set; }
}
