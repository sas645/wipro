using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CourierTrack.Shared;

public static class CachingExtensions
{
    /// <summary>Azure Cache for Redis when Redis:ConnectionString is set, in-memory IDistributedCache otherwise.</summary>
    public static IServiceCollection AddCourierCache(this IServiceCollection services, IConfiguration config)
    {
        var redis = config["Redis:ConnectionString"];
        if (string.IsNullOrWhiteSpace(redis)) services.AddDistributedMemoryCache();
        else services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = "couriertrack:"; });
        return services;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Generic cache-aside helper.</summary>
    public static async Task<T?> GetOrSetAsync<T>(this IDistributedCache cache, string key, Func<Task<T?>> factory, TimeSpan ttl, CancellationToken ct = default)
        where T : class
    {
        var hit = await cache.GetStringAsync(key, ct);
        if (hit is not null) return JsonSerializer.Deserialize<T>(hit, Json);

        var value = await factory();
        if (value is not null)
            await cache.SetStringAsync(key, JsonSerializer.Serialize(value, Json), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);
        return value;
    }
}
