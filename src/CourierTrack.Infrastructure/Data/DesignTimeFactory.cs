using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CourierTrack.Infrastructure.Data;

/// <summary>Lets <c>dotnet ef migrations add</c> build the context without starting the web host.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<CourierDbContext>
{
    public CourierDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__CourierDb")
                 ?? "Server=localhost,1433;Database=CourierTrack;User Id=sa;Password=Your_strong_Pass123;TrustServerCertificate=True";
        return new CourierDbContext(new DbContextOptionsBuilder<CourierDbContext>().UseSqlServer(cs).Options);
    }
}
