using CourierTrack.Application.Abstractions;
using CourierTrack.Domain.Entities;
using CourierTrack.Infrastructure.Data;
using CourierTrack.Infrastructure.Repositories;
using CourierTrack.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CourierTrack.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<CourierDbContext>(o => o.UseSqlServer(
            config.GetConnectionString("CourierDb"),
            sql => sql.EnableRetryOnFailure(5)));

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<CourierDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IShipmentRepository, ShipmentRepository>();
        services.AddScoped<IHubRepository, HubRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IReportQueries, ReportQueries>();
        services.AddSingleton<IPasswordService, PasswordService>();

        // Storage key lives in Key Vault (secret "Storage--ConnectionString"); falls back to local disk in dev.
        var storage = config["Storage:ConnectionString"];
        if (string.IsNullOrWhiteSpace(storage))
            services.AddSingleton<IFileStorage>(sp => new LocalFileStorage(sp.GetRequiredService<IHostEnvironment>()));
        else
            services.AddSingleton<IFileStorage>(new BlobFileStorage(storage, config["Storage:Container"] ?? "proof-of-delivery"));

        services.AddScoped<DbSeeder>();
        return services;
    }
}
