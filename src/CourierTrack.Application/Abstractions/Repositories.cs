using System.Linq.Expressions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;

namespace CourierTrack.Application.Abstractions;

/// <summary>Generic repository – one implementation serves every entity (generics + LINQ expressions).</summary>
public interface IRepository<T> where T : Entity
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> ListAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default);
    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<T> entities, CancellationToken ct = default);
    void Remove(T entity);
}

public interface IShipmentRepository : IRepository<Shipment>
{
    Task<Shipment?> GetByAwbAsync(string awb, bool includeTimeline = false, CancellationToken ct = default);
    Task<IReadOnlyList<Shipment>> ListForCustomerAsync(int customerId, CancellationToken ct = default);
    Task<IReadOnlyList<Shipment>> SearchAsync(string? term, ShipmentStatus? status, int? hubId, int take, CancellationToken ct = default);
    Task<IReadOnlyList<Shipment>> ListOutForDeliveryAsync(int? hubId, CancellationToken ct = default);
    Task<bool> AwbExistsAsync(string awb, CancellationToken ct = default);
}

public interface IHubRepository : IRepository<Hub>
{
    Task<Hub?> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<Hub?> FindServingPincodeAsync(string pincode, CancellationToken ct = default);
    Task<Route?> FindRouteAsync(int originHubId, int destinationHubId, CancellationToken ct = default);
}

public interface IUserRepository : IRepository<AppUser>
{
    Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default);
}

/// <summary>Read-side queries that are backed by SQL objects (view + stored procedure).</summary>
public interface IReportQueries
{
    Task<IReadOnlyList<FailedDeliveryRow>> GetFailedDeliveriesAsync(DateTime from, DateTime to, int? hubId, CancellationToken ct = default);
    Task<IReadOnlyList<TimelineRow>> GetTimelineAsync(string awb, CancellationToken ct = default);
    Task<DashboardStats> GetStatsAsync(CancellationToken ct = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

/// <summary>Stores proof-of-delivery photos. Local disk in dev, Azure Blob in cloud (key from Key Vault).</summary>
public interface IFileStorage
{
    Task<string> SaveAsync(string fileName, Stream content, string contentType, CancellationToken ct = default);
}
