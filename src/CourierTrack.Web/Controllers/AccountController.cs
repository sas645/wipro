using System.Security.Claims;
using CourierTrack.Application.Services;
using CourierTrack.Domain.Entities;
using CourierTrack.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourierTrack.Web.Controllers;

[Route("account")]
public class AccountController(IAccountService accounts) : Controller
{
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await accounts.ValidateAsync(model.Email, model.Password, ct);
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "That email and password don't match.");
            return View(model);
        }

        await SignInAsync(user);
        return Url.IsLocalUrl(model.ReturnUrl) ? LocalRedirect(model.ReturnUrl!) : RedirectToAction("Workspace", "Home");
    }

    [HttpGet("register")]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await accounts.RegisterCustomerAsync(model.FullName, model.Email, model.Phone, model.Password, ct);
        await SignInAsync(user);
        TempData["Toast.Success"] = $"Welcome aboard, {user.FullName.Split(' ')[0]}.";
        return RedirectToAction("Index", "Shipments");
    }

    /// <summary>Remote validation endpoint used by [Remote] on RegisterViewModel.Email.</summary>
    [AcceptVerbs("GET", "POST"), Route("email-available")]
    public async Task<IActionResult> EmailAvailable(string email, CancellationToken ct)
        => Json(!await accounts.EmailTakenAsync(email ?? string.Empty, ct));

    [HttpPost("logout"), Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        HttpContext.Session.Clear();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet("denied")]
    public IActionResult Denied() => View();

    private Task SignInAsync(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role.ToString())
        };
        if (user.HubId is { } hubId)
        {
            claims.Add(new Claim("hub_id", hubId.ToString()));
            claims.Add(new Claim("hub_code", user.Hub?.Code ?? string.Empty));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties { IsPersistent = true });
    }
}
