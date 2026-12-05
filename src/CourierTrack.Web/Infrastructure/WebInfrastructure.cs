using System.Diagnostics;
using System.Text.RegularExpressions;
using CourierTrack.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace CourierTrack.Web.Infrastructure;

public static class Policies
{
    public const string Customer = nameof(Customer);
    public const string HubOps = nameof(HubOps);
    public const string Delivery = nameof(Delivery);
    public const string Admin = nameof(Admin);
}

public static class FeatureFlags
{
    /// <summary>M3 feature flag (Azure App Configuration): ask agents for a proof-of-delivery photo.</summary>
    public const string ProofOfDeliveryPhoto = "ProofOfDeliveryPhoto";
}

/// <summary>Route constraint: <c>{awb:awb}</c> only matches well-formed AWB numbers (CT + 10 digits).</summary>
public sealed partial class AwbRouteConstraint : IRouteConstraint
{
    [GeneratedRegex("^CT[0-9]{10}$", RegexOptions.IgnoreCase)]
    private static partial Regex Awb();

    public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection)
        => values.TryGetValue(routeKey, out var v) && v is string s && Awb().IsMatch(s);
}

/// <summary>Custom action filter: logs every action with user, duration and result status.</summary>
public sealed class LogActionFilter(ILogger<LogActionFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var sw = Stopwatch.StartNew();
        var executed = await next();
        sw.Stop();
        logger.LogInformation("{Method} {Action} by {User} -> {Status} in {Elapsed} ms",
            context.HttpContext.Request.Method,
            context.ActionDescriptor.DisplayName,
            context.HttpContext.User.Identity?.Name ?? "anonymous",
            executed.Exception is null ? context.HttpContext.Response.StatusCode : 500,
            sw.ElapsedMilliseconds);
    }
}

/// <summary>Custom exception filter: business-rule errors become friendly messages instead of a 500 page.</summary>
public sealed class DomainExceptionFilter(ILogger<DomainExceptionFilter> logger, ITempDataDictionaryFactory tempData) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DomainException ex) return;

        logger.LogWarning("Business rule violated: {Message}", ex.Message);
        var isAjax = context.HttpContext.Request.Headers.XRequestedWith == "XMLHttpRequest"
                     || context.HttpContext.Request.Path.StartsWithSegments("/api");

        if (isAjax)
        {
            context.Result = new ObjectResult(new { error = ex.Message })
            { StatusCode = ex is NotFoundException ? 404 : 422 };
        }
        else
        {
            tempData.GetTempData(context.HttpContext)["Toast.Error"] = ex.Message;
            var referer = context.HttpContext.Request.Headers.Referer.ToString();
            context.Result = string.IsNullOrEmpty(referer) ? new RedirectResult("/") : new RedirectResult(referer);
        }
        context.ExceptionHandled = true;
    }
}

/// <summary>OWASP-recommended response headers (also used by every microservice in M2).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task Invoke(HttpContext ctx)
    {
        var h = ctx.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(self), geolocation=(), microphone=()";
        h.ContentSecurityPolicy =
            "default-src 'self'; " +
            "script-src 'self' https://cdnjs.cloudflare.com; " +
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
            "font-src 'self' https://fonts.gstatic.com; " +
            "img-src 'self' data: blob: https://*.blob.core.windows.net; " +
            "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        return next(ctx);
    }
}
