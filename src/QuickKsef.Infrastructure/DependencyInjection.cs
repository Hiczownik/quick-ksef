using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Auth;
using QuickKsef.Application.Common;
using QuickKsef.Application.Contractors;
using QuickKsef.Application.Invoices;
using QuickKsef.Application.Ksef;
using QuickKsef.Infrastructure.Ksef;
using QuickKsef.Infrastructure.Ksef.Api;
using QuickKsef.Infrastructure.Ksef.Fa3;
using QuickKsef.Infrastructure.Pdf;
using QuickKsef.Infrastructure.Identity;
using QuickKsef.Infrastructure.Persistence;
using QuickKsef.Infrastructure.VatWhiteList;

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
        AddVatWhiteList(services);
        AddKsef(services, configuration);

        // Free Community license: for individuals, open source and companies under $1M annual revenue.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        services.AddSingleton<IInvoicePdfGenerator, InvoicePdfGenerator>();
        services.AddSingleton<IInvoiceXmlWriter, Fa3InvoiceWriter>();

        return services;
    }

    private static void AddKsef(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KsefOptions>().BindConfiguration(KsefOptions.SectionName);

        var environment = configuration.GetValue($"{KsefOptions.SectionName}:Environment", KsefEnvironment.Fake);
        if (environment == KsefEnvironment.Fake)
        {
            // Singleton: it remembers sent invoices between requests, like the real KSeF would.
            services.AddSingleton<IKsefClient, FakeKsefClient>();
            return;
        }

        services.AddHttpClient<KsefApi>((sp, http) =>
                http.BaseAddress = sp.GetRequiredService<IOptions<KsefOptions>>().Value.BaseAddress)
            .AddStandardResilienceHandler(resilience =>
            {
                // Never repeat a POST automatically: retrying "send invoice" after a timeout could send it twice.
                resilience.Retry.DisableForUnsafeHttpMethods();
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
                // The circuit breaker must observe at least two attempt timeouts.
                resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
            });
        services.AddScoped<KsefEncryption>();
        services.AddScoped<KsefAuthenticator>();
        services.AddScoped<IKsefClient, KsefClient>();
    }

    private static void AddVatWhiteList(IServiceCollection services)
    {
        services.AddMemoryCache();

        services.AddOptions<VatWhiteListOptions>()
            .BindConfiguration(VatWhiteListOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IVatWhiteList, VatWhiteListClient>((sp, http) =>
                http.BaseAddress = sp.GetRequiredService<IOptions<VatWhiteListOptions>>().Value.BaseAddress)
            .AddStandardResilienceHandler(resilience =>
            {
                // A user is waiting for the form to fill in, so give up quickly and let them type the data.
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(4);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
                resilience.Retry.MaxRetryAttempts = 2;
            });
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
