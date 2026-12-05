using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Domain;
using CourierTrack.Web.Infrastructure;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Controllers;

/// <summary>Customer area. Uses conventional routing (see Program.cs: "book", "shipments/{awb:awb}").</summary>
[Authorize(Policy = Policies.Customer)]
public class ShipmentsController(IShipmentService shipments, IPricingService pricing, IHubService hubs) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
        => View(await shipments.ListForCustomerAsync(User.GetId(), ct));

    [HttpGet]
    public IActionResult Book() => View(new BookShipmentViewModel());

    [HttpPost]
    public async Task<IActionResult> Book(BookShipmentViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        var result = await shipments.BookAsync(model.ToCommand(User.GetId()), ct);
        TempData["Toast.Success"] = $"Booked! Your AWB is {result.AwbNumber}.";
        return RedirectToAction(nameof(Details), new { awb = result.AwbNumber });
    }

    /// <summary>Ajax: live price as the customer types weights/dimensions.</summary>
    [HttpPost]
    public async Task<IActionResult> Quote([FromBody] BookShipmentViewModel model, CancellationToken ct)
    {
        if (model.SenderPincode.Length != 6 || model.ReceiverPincode.Length != 6 || model.Parcels.Count == 0)
            return Json(new { ready = false });

        try
        {
            var q = await pricing.QuoteAsync(new QuoteRequest(model.SenderPincode, model.ReceiverPincode, model.ServiceLevel,
                model.ToParcels(), model.DeclaredValue, model.IsInsured), ct);
            return Json(new { ready = true, quote = q });
        }
        catch (DomainException ex)
        {
            return Json(new { ready = false, error = ex.Message });
        }
    }

    /// <summary>Remote validation + availability check: is this pincode served by a hub?</summary>
    [AcceptVerbs("GET", "POST"), AllowAnonymous]
    public async Task<IActionResult> Serviceable(string? senderPincode, string? receiverPincode, CancellationToken ct)
    {
        var pin = senderPincode ?? receiverPincode ?? string.Empty;
        return Json(pin.Length == 6 && await hubs.FindServingAsync(pin, ct) is not null);
    }

    public async Task<IActionResult> Details(string awb, CancellationToken ct)
    {
        var s = await shipments.GetAsync(awb, ct);
        if (s.CustomerId != User.GetId() && !User.IsInRole("Admin")) return Forbid();
        return View(s);
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(string awb, CancellationToken ct)
    {
        await shipments.CancelAsync(awb, User.GetId(), ct);
        TempData["Toast.Success"] = $"Shipment {awb} cancelled.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Reschedule(RescheduleViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Toast.Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Details), new { awb = model.AwbNumber });
        }
        await shipments.RescheduleAsync(model.AwbNumber, model.Date, model.Slot, ct);
        TempData["Toast.Success"] = $"Delivery rescheduled to {model.Date:ddd, dd MMM} ({model.Slot}).";
        return RedirectToAction(nameof(Details), new { awb = model.AwbNumber });
    }
}
