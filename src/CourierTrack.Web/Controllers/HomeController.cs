using System.Security.Claims;
using CourierTrack.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Controllers;

public static class ClaimsExtensions
{
    public static int GetId(this ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");

    public static int? GetHubId(this ClaimsPrincipal user)
        => int.TryParse(user.FindFirstValue("hub_id"), out var id) ? id : null;

    public static UserRole? GetRole(this ClaimsPrincipal user)
        => Enum.TryParse<UserRole>(user.FindFirstValue(ClaimTypes.Role), out var r) ? r : null;
}

public class HomeController(Application.Services.IShipmentService shipments, IWebHostEnvironment env) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction(nameof(Workspace));

        // Demo convenience only: show a few sample AWBs on the landing page in Development.
        ViewBag.Samples = env.IsDevelopment()
            ? (await shipments.SearchAsync(null, null, null, ct)).Select(s => s.AwbNumber).Take(3).ToList()
            : new List<string>();
        return View();
    }

    /// <summary>Sends each role to its own landing screen.</summary>
    [Route("workspace")]
    public IActionResult Workspace() => User.GetRole() switch
    {
        UserRole.Admin => RedirectToAction("Index", "Admin"),
        UserRole.HubStaff => RedirectToAction("Scan", "Hub"),
        UserRole.DeliveryAgent => RedirectToAction("Index", "Deliveries"),
        UserRole.Customer => RedirectToAction("Index", "Shipments"),
        _ => View(nameof(Index))
    };

    [Route("error")]
    public IActionResult Error() => View();
}
