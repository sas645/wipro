using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Web.Infrastructure;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;

namespace CourierTrack.Web.Controllers;

[Authorize(Policy = Policies.Delivery)]
[Route("deliveries")]
public class DeliveriesController(IDeliveryService deliveries, IFeatureManager features) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.PodEnabled = await features.IsEnabledAsync(FeatureFlags.ProofOfDeliveryPhoto);
        var hub = User.IsInRole("Admin") ? null : User.GetHubId();
        return View(await deliveries.RunSheetAsync(hub, ct));
    }

    [HttpPost("attempt")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Attempt(AttemptViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Toast.Error"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            return RedirectToAction(nameof(Index));
        }

        var podOn = await features.IsEnabledAsync(FeatureFlags.ProofOfDeliveryPhoto);
        await using var photo = podOn ? model.ProofPhoto?.OpenReadStream() : null;

        var attempt = await deliveries.RecordAttemptAsync(
            new AttemptCommand(model.AwbNumber, model.Outcome, model.Reason, User.GetId(), model.Notes),
            photo, model.ProofPhoto?.FileName, ct);

        TempData["Toast.Success"] = attempt.Outcome == Domain.AttemptOutcome.Delivered
            ? $"{model.AwbNumber} marked delivered."
            : $"Attempt {attempt.AttemptNumber} for {model.AwbNumber} recorded as failed.";
        return RedirectToAction(nameof(Index));
    }
}
