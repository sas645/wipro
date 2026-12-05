using CourierTrack.Application;
using CourierTrack.Infrastructure;
using CourierTrack.Infrastructure.Data;
using CourierTrack.Shared;
using Microsoft.EntityFrameworkCore;

// Shipment service: owns bookings, hubs, scans and delivery attempts (database: CourierTrack_Shipments).
// Reuses the tested domain + service layer from M1 – the microservice is a new host, not a rewrite.
var builder = WebApplication.CreateBuilder(args);
builder.AddKeyVaultIfConfigured();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddCourierJwt(builder.Configuration);
builder.Services.AddEventBus(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<CourierDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
}

app.UseExceptionHandler();
app.UseSecureHeaders();
app.UseInternalKeyGuard(app.Configuration);
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapHealthChecks("/health");
app.MapControllers();
app.Run();
