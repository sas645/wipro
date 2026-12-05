using System.Threading.RateLimiting;
using CourierTrack.Shared;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

// Ocelot API gateway: one public entry point, JWT validated at the edge, then routed to the right service.
var builder = WebApplication.CreateBuilder(args);
builder.AddKeyVaultIfConfigured();

builder.Configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: true)
                     .AddJsonFile($"ocelot.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true);

// In Azure every service is its own App Service. Settings like Downstream:Shipment = "ct-dev-shipment.azurewebsites.net"
// re-point the matching routes to https://<host>:443 without keeping a third copy of ocelot.json.
var downstream = builder.Configuration.GetSection("Downstream");
if (downstream.GetChildren().Any())
{
    var overrides = new Dictionary<string, string?>();
    var routes = builder.Configuration.GetSection("Routes").GetChildren().ToList();
    for (var i = 0; i < routes.Count; i++)
    {
        var service = (routes[i]["DownstreamHostAndPorts:0:Port"], routes[i]["DownstreamHostAndPorts:0:Host"]) switch
        {
            ("5101", _) or (_, "shipment-api") => "Shipment",
            ("5102", _) or (_, "tracking-api") => "Tracking",
            ("5103", _) or (_, "notification-api") => "Notification",
            _ => null
        };
        if (service is null || downstream[service] is not { Length: > 0 } host) continue;
        overrides[$"Routes:{i}:DownstreamScheme"] = "https";
        overrides[$"Routes:{i}:DownstreamHostAndPorts:0:Host"] = host;
        overrides[$"Routes:{i}:DownstreamHostAndPorts:0:Port"] = "443";
    }
    builder.Configuration.AddInMemoryCollection(overrides);
}

builder.Services.AddCourierJwt(builder.Configuration);   // same signing key as the services, scheme "Bearer"
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5080"])
    .AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddOcelot(builder.Configuration);

// Edge rate limit per client IP (stricter for the token endpoint to slow down password guessing).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return ctx.Request.Path.StartsWithSegments("/auth")
            ? RateLimitPartition.GetFixedWindowLimiter("auth:" + ip, _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetFixedWindowLimiter("api:" + ip, _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) });
    });
});

var app = builder.Build();
app.UseSecureHeaders();
app.UseRateLimiter();
app.UseCors();
// Ocelot is terminal, so the gateway's own root/health response is answered before it.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path == "/" || ctx.Request.Path == "/health")
    {
        await ctx.Response.WriteAsJsonAsync(new { service = "CourierTrack API Gateway", status = "Healthy" });
        return;
    }
    await next();
});
await app.UseOcelot();
app.Run();
