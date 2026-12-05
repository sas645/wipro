using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Web.Infrastructure;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Controllers;

[Authorize(Policy = Policies.HubOps)]
[Route("hub")]
public class HubController(IScanService scans, IHubService hubs, IShipmentService shipments) : Controller
{
    [HttpGet("scan")]
    public async Task<IActionResult> Scan(CancellationToken ct)
    {
        ViewBag.Hubs = await hubs.ListAsync(ct);
        return View(new ScanViewModel { HubId = User.GetHubId() ?? 0 });
    }

    /// <summary>Ajax scan from the scan console – returns JSON so the feed updates instantly.</summary>
    [HttpPost("scan")]
    public async Task<IActionResult> Scan([FromForm] ScanViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return UnprocessableEntity(new { error = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage });

        var result = await scans.ScanAsync(new ScanCommand(model.AwbNumber, model.HubId, model.ScanType, User.GetId(), model.Remarks), ct);
        return Json(new
        {
            awb = result.AwbNumber,
            status = result.NewStatus.ToString(),
            label = TrackingService.Humanize(result.NewStatus.ToString()),
            hub = result.HubCode,
            at = result.ScannedAt.ToLocalTime().ToString("HH:mm:ss")
        });
    }

    /// <summary>Ajax search + filter for the hub inventory table.</summary>
    [HttpGet("inventory")]
    public async Task<IActionResult> Inventory(string? q, ShipmentStatus? status, CancellationToken ct)
    {
        var list = await shipments.SearchAsync(q, status, User.IsInRole("Admin") ? null : User.GetHubId(), ct);
        if (Request.Headers.XRequestedWith == "XMLHttpRequest") return PartialView("_ShipmentRows", list);
        return View(list);
    }
}
