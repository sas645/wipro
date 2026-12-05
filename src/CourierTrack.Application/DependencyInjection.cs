using CourierTrack.Application.Abstractions;
using CourierTrack.Application.Pricing;
using CourierTrack.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CourierTrack.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IAwbGenerator, AwbGenerator>();
        services.AddSingleton<IShipmentEvents, ShipmentEvents>();
        services.AddSingleton<ICsvService, CsvService>();

        services.AddSingleton<IPricingStrategy, StandardPricing>();
        services.AddSingleton<IPricingStrategy, ExpressPricing>();
        services.AddSingleton<IPricingStrategy, SameDayPricing>();

        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<IShipmentService, ShipmentService>();
        services.AddScoped<ITrackingService, TrackingService>();
        services.AddScoped<IScanService, ScanService>();
        services.AddScoped<IDeliveryService, DeliveryService>();
        services.AddScoped<IHubService, HubService>();
        services.AddScoped<IAccountService, AccountService>();
        return services;
    }
}
