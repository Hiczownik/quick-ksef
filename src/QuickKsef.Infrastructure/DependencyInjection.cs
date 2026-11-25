using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException(
                "Connection string 'Database' is missing. For local development, set it with dotnet user-secrets (see README).");

        services.AddDbContext<QuickKsefDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                // Retries transient errors, e.g. while a serverless Azure SQL database wakes up.
                sql.EnableRetryOnFailure()));

        services.AddHealthChecks()
            .AddDbContextCheck<QuickKsefDbContext>("database");

        return services;
    }
}
