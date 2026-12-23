using MarketPro.Application.Common.Interfaces;
using MarketPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketPro.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default")
                 ?? "Server=(localdb)\\MSSQLLocalDB;Database=MarketProDb;Trusted_Connection=True;TrustServerCertificate=True;";

        // The provider can be pinned with Database:Provider, otherwise it is read
        // from the shape of the connection string, so the same build runs on a
        // PostgreSQL host and on SQL Server without a rebuild.
        var provider = config["Database:Provider"];
        if (string.IsNullOrWhiteSpace(provider))
        {
            provider = cs.TrimStart().StartsWith("Host=", StringComparison.OrdinalIgnoreCase) ||
                       cs.Contains("Host=", StringComparison.OrdinalIgnoreCase) &&
                       !cs.Contains("Server=", StringComparison.OrdinalIgnoreCase)
                ? "Postgres"
                : "SqlServer";
        }

        services.AddDbContext<AppDbContext>(opt =>
        {
#if DEBUG
            // Local development and the test harness only. The deployed host runs
            // PostgreSQL, and its folder carries just the Npgsql assemblies, so the
            // Release build must not reference the other providers at all.
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                opt.UseSqlite(cs);
                return;
            }
            if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                opt.UseSqlServer(cs);
                return;
            }
#endif
            opt.UseNpgsql(cs);
        });

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        return services;
    }
}
