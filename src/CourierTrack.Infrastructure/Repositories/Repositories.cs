using System.Linq.Expressions;
using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using CourierTrack.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CourierTrack.Infrastructure.Repositories;

public class Repository<T>(CourierDbContext db) : IRepository<T> where T : Entity
{
    protected readonly CourierDbContext Db = db;
    protected DbSet<T> Set => Db.Set<T>();

    public virtual Task<T?> GetByIdAsync(int id, CancellationToken ct = default) => Set.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<T>> ListAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default)
        => await (predicate is null ? Set : Set.Where(predicate)).AsNoTracking().ToListAsync(ct);

    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default) => Set.AnyAsync(predicate, ct);

    public async Task AddAsync(T entity, CancellationToken ct = default) => await Set.AddAsync(entity, ct);

    public Task AddRangeAsync(IEnumerable<T> entities, CancellationToken ct = default) => Set.AddRangeAsync(entities, ct);

    public void Remove(T entity) => Set.Remove(entity);
}

public sealed class ShipmentRepository(CourierDbContext db) : Repository<Shipment>(db), IShipmentRepository
{
    private IQueryable<Shipment> WithHubs => Set.Include(s => s.OriginHub).Include(s => s.DestinationHub).Include(s => s.CurrentHub);

    public Task<Shipment?> GetByAwbAsync(string awb, bool includeTimeline = false, CancellationToken ct = default)
    {
        var q = WithHubs.Include(s => s.Parcels).AsQueryable();
        if (includeTimeline)
            q = q.Include(s => s.Parcels).ThenInclude(p => p.ScanEvents).ThenInclude(e => e.Hub)
                 .Include(s => s.DeliveryAttempts).ThenInclude(a => a.Agent)
                 .AsSplitQuery();
        return q.FirstOrDefaultAsync(s => s.AwbNumber == awb, ct);
    }

    public async Task<IReadOnlyList<Shipment>> ListForCustomerAsync(int customerId, CancellationToken ct = default)
        => await WithHubs.AsNoTracking().Where(s => s.CustomerId == customerId)
            .OrderByDescending(s => s.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Shipment>> SearchAsync(string? term, ShipmentStatus? status, int? hubId, int take, CancellationToken ct = default)
    {
        var q = WithHubs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(term))
        {
            var t = term.ToUpper();
            q = q.Where(s => s.AwbNumber.StartsWith(t) || s.ReceiverPhone.StartsWith(term) || s.ReceiverName.Contains(term));
        }
        if (status is not null) q = q.Where(s => s.Status == status);
        if (hubId is not null) q = q.Where(s => s.CurrentHubId == hubId || s.DestinationHubId == hubId);
        return await q.OrderByDescending(s => s.LastUpdatedAt).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Shipment>> ListOutForDeliveryAsync(int? hubId, CancellationToken ct = default)
        => await WithHubs.AsNoTracking().Include(s => s.DeliveryAttempts)
            .Where(s => s.Status == ShipmentStatus.OutForDelivery && (hubId == null || s.DestinationHubId == hubId))
            .OrderBy(s => s.ReceiverPincode).ToListAsync(ct);

    public Task<bool> AwbExistsAsync(string awb, CancellationToken ct = default) => Set.AnyAsync(s => s.AwbNumber == awb, ct);
}

public sealed class HubRepository(CourierDbContext db) : Repository<Hub>(db), IHubRepository
{
    public Task<Hub?> GetByCodeAsync(string code, CancellationToken ct = default)
        => Set.FirstOrDefaultAsync(h => h.Code == code, ct);

    /// <summary>A hub serves every pincode in its postal sorting district (first 3 digits).</summary>
    public Task<Hub?> FindServingPincodeAsync(string pincode, CancellationToken ct = default)
    {
        if (pincode.Length != 6) return Task.FromResult<Hub?>(null);
        var district = pincode[..3];
        return Set.Where(h => h.IsActive && h.Pincode.StartsWith(district))
                  .OrderBy(h => h.Pincode == pincode ? 0 : 1).FirstOrDefaultAsync(ct);
    }

    public Task<Route?> FindRouteAsync(int originHubId, int destinationHubId, CancellationToken ct = default)
        => Db.Routes.Include(r => r.Stops)
            .Where(r => r.IsActive
                        && r.Stops.Any(s => s.HubId == originHubId)
                        && r.Stops.Any(s => s.HubId == destinationHubId)
                        && r.Stops.First(s => s.HubId == originHubId).Sequence < r.Stops.First(s => s.HubId == destinationHubId).Sequence)
            .OrderBy(r => r.TransitDays).FirstOrDefaultAsync(ct);
}

public sealed class UserRepository(CourierDbContext db) : Repository<AppUser>(db), IUserRepository
{
    public Task<AppUser?> GetByEmailAsync(string email, CancellationToken ct = default)
        => Set.Include(u => u.Hub).FirstOrDefaultAsync(u => u.Email == email, ct);
}
