using System.Text.Json;
using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Web.Infrastructure;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;

namespace CourierTrack.Web.Controllers;

/// <summary>Public tracking: full page at /track/{awb} and an Ajax JSON/partial endpoint used by the search box.</summary>
[Route("track")]
public class TrackController(
    ITrackingService tracking,
    IGatewayTrackingClient gateway,
    IFeatureManager features,
    IAwbGenerator awbs) : Controller
{
    private const string RecentKey = "recent-awbs";

    [HttpGet("")]
    [HttpGet("{awb:awb}")]
    [HttpGet("/t/{awb:awb}")] // short link printed on the shipping label
    public async Task<IActionResult> Index(string? awb, CancellationToken ct)
    {
        TrackingView? result = null;
        if (!string.IsNullOrWhiteSpace(awb))
        {
            result = await LookupAsync(awb, ct);
            if (result is not null) Remember(result.AwbNumber);
        }
        return View(new TrackPageModel(awb?.ToUpperInvariant(), result, Recent()));
    }

    /// <summary>Ajax: returns the rendered timeline partial (or a 404 partial) – no full page reload.</summary>
    [HttpGet("lookup")]
    public async Task<IActionResult> Lookup(string awb, CancellationToken ct)
    {
        awb = (awb ?? string.Empty).Trim().ToUpperInvariant();
        if (!awbs.IsValid(awb))
            return StatusCode(422, new { error = "That doesn't look like a CourierTrack AWB. It starts with CT followed by 10 digits." });

        var result = await LookupAsync(awb, ct);
        if (result is null) return NotFound(new { error = $"No shipment found for {awb}." });

        Remember(result.AwbNumber);
        return PartialView("_TrackingResult", result);
    }

    private async Task<TrackingView?> LookupAsync(string awb, CancellationToken ct)
    {
        if (await features.IsEnabledAsync("UseMicroservices"))
            return await gateway.TrackAsync(awb, ct) ?? await tracking.TrackAsync(awb, ct);
        return await tracking.TrackAsync(awb, ct);
    }

    private IReadOnlyList<string> Recent()
    {
        var json = HttpContext.Session.GetString(RecentKey);
        return json is null ? [] : JsonSerializer.Deserialize<List<string>>(json) ?? [];
    }

    private void Remember(string awb)
    {
        var list = Recent().Where(a => a != awb).Prepend(awb).Take(5).ToList();
        HttpContext.Session.SetString(RecentKey, JsonSerializer.Serialize(list));
    }
}
