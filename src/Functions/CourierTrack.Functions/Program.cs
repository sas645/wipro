using CourierTrack.Shared;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

// Typed client for the Shipment service's /internal endpoints. The key is a Key Vault reference in app settings.
builder.Services.AddHttpClient("shipment", (sp, c) =>
{
    var cfg = sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
    c.BaseAddress = new Uri(cfg["ShipmentApi:BaseUrl"] ?? "http://localhost:5101");
    c.DefaultRequestHeaders.Add(InternalKey.Header, cfg["Internal:ApiKey"] ?? cfg["Internal__ApiKey"]);
});

builder.Build().Run();
