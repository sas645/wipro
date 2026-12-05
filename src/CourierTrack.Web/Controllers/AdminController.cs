using CourierTrack.Application;
using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Services;
using CourierTrack.Domain.Entities;
using CourierTrack.Web.Infrastructure;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Controllers;

[Authorize(Policy = Policies.Admin)]
[Route("admin")]
public class AdminController(IReportQueries reports, IShipmentService shipments, IHubService hubs, ICsvService csv) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var stats = await reports.GetStatsAsync(ct);
        var recent = await shipments.SearchAsync(null, null, null, ct);
        return View(new DashboardViewModel(stats, recent.Take(8).ToList(), await hubs.ListAsync(ct)));
    }

    [HttpGet("reports/failed-deliveries")]
    public async Task<IActionResult> FailedDeliveries(DateTime? from, DateTime? to, int? hubId, CancellationToken ct)
    {
        var (f, t) = Range(from, to);
        var rows = await reports.GetFailedDeliveriesAsync(f, t, hubId, ct);
        return View(new FailedReportViewModel(f, t.AddDays(-1), hubId, rows, await hubs.ListAsync(ct)));
    }

    /// <summary>File I/O: CSV export of the failed-delivery report (rows come from SQL view vw_FailedDeliveryReport).</summary>
    [HttpGet("reports/failed-deliveries.csv")]
    public async Task<IActionResult> FailedDeliveriesCsv(DateTime? from, DateTime? to, int? hubId, CancellationToken ct)
    {
        var (f, t) = Range(from, to);
        var rows = await reports.GetFailedDeliveriesAsync(f, t, hubId, ct);
        var bytes = csv.Write(rows,
            new CsvColumn<FailedDeliveryRow>("AWB", r => r.AwbNumber),
            new CsvColumn<FailedDeliveryRow>("Receiver", r => r.ReceiverName),
            new CsvColumn<FailedDeliveryRow>("Phone", r => r.ReceiverPhone),
            new CsvColumn<FailedDeliveryRow>("Hub", r => r.HubCode),
            new CsvColumn<FailedDeliveryRow>("City", r => r.HubCity),
            new CsvColumn<FailedDeliveryRow>("Attempt", r => r.AttemptNumber),
            new CsvColumn<FailedDeliveryRow>("Attempted at (UTC)", r => r.AttemptedAt),
            new CsvColumn<FailedDeliveryRow>("Reason", r => r.FailureReason),
            new CsvColumn<FailedDeliveryRow>("Agent", r => r.AgentName),
            new CsvColumn<FailedDeliveryRow>("Notes", r => r.Notes));
        return File(bytes, "text/csv", $"failed-deliveries-{f:yyyyMMdd}-{t.AddDays(-1):yyyyMMdd}.csv");
    }

    [HttpGet("timeline/{awb:awb}")]
    public async Task<IActionResult> Timeline(string awb, CancellationToken ct)
        => Json(await reports.GetTimelineAsync(awb.ToUpperInvariant(), ct)); // stored procedure usp_GetShipmentTimeline

    [HttpGet("hubs")]
    public async Task<IActionResult> Hubs(CancellationToken ct) => View(await hubs.ListAsync(ct));

    [HttpGet("hubs.csv")]
    public async Task<IActionResult> HubsCsv(CancellationToken ct)
    {
        var bytes = csv.Write(await hubs.ListAsync(ct),
            new CsvColumn<Hub>("Code", h => h.Code), new CsvColumn<Hub>("Name", h => h.Name),
            new CsvColumn<Hub>("City", h => h.City), new CsvColumn<Hub>("State", h => h.State),
            new CsvColumn<Hub>("Pincode", h => h.Pincode), new CsvColumn<Hub>("Latitude", h => h.Latitude),
            new CsvColumn<Hub>("Longitude", h => h.Longitude));
        return File(bytes, "text/csv", "hubs.csv");
    }

    [HttpPost("hubs/import")]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> ImportHubs(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0 || !file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Toast.Error"] = "Choose a .csv file to import.";
            return RedirectToAction(nameof(Hubs));
        }
        await using var stream = file.OpenReadStream();
        var result = await hubs.ImportCsvAsync(stream, ct);
        TempData[result.Errors.Count == 0 ? "Toast.Success" : "Toast.Error"] =
            $"Imported {result.Imported} hub(s), skipped {result.Skipped}." + (result.Errors.Count > 0 ? " " + string.Join(" ", result.Errors.Take(3)) : "");
        return RedirectToAction(nameof(Hubs));
    }

    [HttpGet("hubs/code-available")]
    public async Task<IActionResult> CodeAvailable(string code, CancellationToken ct) => Json(!await hubs.CodeExistsAsync(code ?? "", ct));

    private static (DateTime from, DateTime toExclusive) Range(DateTime? from, DateTime? to)
    {
        var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        var f = (from ?? t.AddDays(-30)).Date;
        return (f, t);
    }
}
