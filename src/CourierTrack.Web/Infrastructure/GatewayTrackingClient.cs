using System.Net.Http.Json;
using CourierTrack.Application;

namespace CourierTrack.Web.Infrastructure;

/// <summary>
/// M2: when the <c>UseMicroservices</c> feature flag is on, the public tracking page reads through the
/// Ocelot gateway (Tracking service, Redis-cached) instead of the local database.
/// </summary>
public interface IGatewayTrackingClient
{
    Task<TrackingView?> TrackAsync(string awb, CancellationToken ct = default);
}

public sealed class GatewayTrackingClient(HttpClient http, ILogger<GatewayTrackingClient> logger) : IGatewayTrackingClient
{
    public async Task<TrackingView?> TrackAsync(string awb, CancellationToken ct = default)
    {
        try
        {
            var res = await http.GetAsync($"/tracking/{Uri.EscapeDataString(awb)}", ct);
            return res.IsSuccessStatusCode ? await res.Content.ReadFromJsonAsync<TrackingView>(ct) : null;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Gateway unavailable, falling back to local tracking");
            return null;
        }
    }
}
