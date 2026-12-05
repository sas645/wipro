using Azure.Identity;
using CourierTrack.Application;
using CourierTrack.Application.Services;
using CourierTrack.Infrastructure;
using CourierTrack.Infrastructure.Data;
using CourierTrack.Web.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.FeatureManagement;

var builder = WebApplication.CreateBuilder(args);

// ---- M3: secrets from Azure Key Vault + shared settings / feature flags from Azure App Configuration ----
// Both are optional so the app runs locally with no Azure dependency. In Azure the App Service's
// managed identity (DefaultAzureCredential) reads them – no secret is ever stored in config files.
var credential = new DefaultAzureCredential();
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } kv)
    builder.Configuration.AddAzureKeyVault(new Uri(kv), credential);

if (builder.Configuration["AppConfig:Endpoint"] is { Length: > 0 } appConfig)
{
    builder.Configuration.AddAzureAppConfiguration(o => o
        .Connect(new Uri(appConfig), credential)
        .Select("CourierTrack:*")
        .TrimKeyPrefix("CourierTrack:")   // shared key "CourierTrack:Gateway:BaseUrl" -> "Gateway:BaseUrl"
        .ConfigureKeyVault(k => k.SetCredential(credential))
        .UseFeatureFlags(f => f.SetRefreshInterval(TimeSpan.FromSeconds(30))));
    builder.Services.AddAzureAppConfiguration();
}

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddFeatureManagement();
builder.Services.AddHttpClient<IGatewayTrackingClient, GatewayTrackingClient>(c =>
    c.BaseAddress = new Uri(builder.Configuration["Gateway:BaseUrl"] ?? "http://localhost:5000"));

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/account/login";
        o.AccessDeniedPath = "/account/denied";
        o.Cookie.Name = "ct.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Customer, p => p.RequireRole("Customer", "Admin"))
    .AddPolicy(Policies.HubOps, p => p.RequireRole("HubStaff", "Admin"))
    .AddPolicy(Policies.Delivery, p => p.RequireRole("DeliveryAgent", "Admin"))
    .AddPolicy(Policies.Admin, p => p.RequireRole("Admin"));

// Session holds the visitor's "recently tracked" AWBs (works for anonymous users too).
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.Cookie.Name = "ct.session";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.IdleTimeout = TimeSpan.FromMinutes(30);
});

builder.Services.Configure<RouteOptions>(o =>
{
    o.LowercaseUrls = false; // keep AWB numbers upper-case in links
    o.ConstraintMap["awb"] = typeof(AwbRouteConstraint); // custom route constraint
});

builder.Services.AddScoped<LogActionFilter>();
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.AddService<LogActionFilter>();
    o.Filters.Add<DomainExceptionFilter>();
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddHealthChecks();

var app = builder.Build();

// Status-change listener (C# event subscription) – audit log line for every transition.
var events = app.Services.GetRequiredService<IShipmentEvents>();
var auditLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ShipmentAudit");
events.StatusChanged += (_, e) => auditLog.LogInformation("[{At:u}] {Awb} -> {Status} @ {Hub}", e.At, e.AwbNumber, e.NewStatus, e.HubCode ?? "-");

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CourierDbContext>();
    await db.Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();
app.UseStaticFiles();
if (app.Configuration["AppConfig:Endpoint"] is { Length: > 0 }) app.UseAzureAppConfiguration();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");

// Custom conventional routes (in addition to attribute routes on controllers)
app.MapControllerRoute("shipment-details", "shipments/{awb:awb}", new { controller = "Shipments", action = "Details" });
app.MapControllerRoute("book", "book", new { controller = "Shipments", action = "Book" });
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Run();

public partial class Program;
