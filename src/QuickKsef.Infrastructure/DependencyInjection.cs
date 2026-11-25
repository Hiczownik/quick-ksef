using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Application.Auth;
using QuickKsef.Application.Common;
using QuickKsef.Infrastructure.Identity;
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
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<QuickKsefDbContext>());

        services.AddHealthChecks()
            .AddDbContextCheck<QuickKsefDbContext>("database");

        services.AddSingleton(TimeProvider.System);

        AddIdentity(services);

        return services;
    }

    private static void AddIdentity(IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 10;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<QuickKsefDbContext>();

        services.AddScoped<TokenService>();
        services.AddScoped<IAuthService, AuthService>();
    }
}
