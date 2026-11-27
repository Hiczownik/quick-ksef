using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Auth;
using QuickKsef.Application.Common;
using QuickKsef.Application.Contractors;
using QuickKsef.Application.Invoices;
using QuickKsef.Application.Ksef;
using QuickKsef.Infrastructure.Ksef;
using QuickKsef.Infrastructure.Ksef.Api;
using QuickKsef.Infrastructure.Jobs;
using QuickKsef.Infrastructure.Ksef.Fa3;
using QuickKsef.Infrastructure.Security;
using QuickKsef.Infrastructure.Pdf;
using QuickKsef.Infrastructure.Identity;
using QuickKsef.Infrastructure.Persistence;
using QuickKsef.Infrastructure.VatWhiteList;
using QuickKsef.Infrastructure.Nbp;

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

        // Tagged "ready": only /health/ready asks the database, so a plain liveness check (/health)
        // doesn't wake up a serverless database that's paused to stay within its free limits.
        services.AddHealthChecks()
            .AddDbContextCheck<QuickKsefDbContext>("database", tags: [HealthTags.Ready]);

        services.AddSingleton(TimeProvider.System);

        AddIdentity(services);
        AddVatWhiteList(services);
        AddExchangeRates(services);
        AddKsef(services, configuration);
        AddSecrets(services);
        AddBackgroundJobs(services, configuration, connectionString);

        // Free Community license: for individuals, open source and companies under $1M annual revenue.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        services.AddSingleton<IInvoicePdfGenerator, InvoicePdfGenerator>();
        services.AddSingleton<IInvoiceXmlWriter, Fa3InvoiceWriter>();

        return services;
    }

    private static void AddSecrets(IServiceCollection services)
    {
        // Keys live in the database, so tokens encrypted before a restart or a new deployment can still be read.
        services.AddDataProtection()
            .SetApplicationName("QuickKsef")
            .PersistKeysToDbContext<QuickKsefDbContext>();
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
    }

    /// <summary>
    /// Data Protection warms up its key ring when the app starts (a hosted service), reading the keys from the
    /// database synchronously. With a paused serverless database that blocked startup until the database woke up
    /// (Kestrel listened only after ~100 s in a test), so the container's health check failed and a deploy would
    /// roll back. Without the warm-up the keys load on first use, in a request that needs the database anyway.
    /// </summary>
    /// <remarks>
    /// Call it after every other registration: AddAuthentication and AddIdentityCore call AddDataProtection
    /// themselves and would add the warm-up back.
    /// </remarks>
    public static IServiceCollection RemoveDataProtectionStartupWarmUp(this IServiceCollection services)
    {
        var warmUps = services
            .Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Name == "DataProtectionHostedService")
            .ToList();
        warmUps.ForEach(service => services.Remove(service));
        return services;
    }

    private static void AddBackgroundJobs(IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        if (!configuration.GetValue("BackgroundJobs:Enabled", true))
        {
            services.AddSingleton<IBackgroundJobs, DisabledBackgroundJobs>();
            return;
        }

        var storage = configuration.GetValue("BackgroundJobs:Storage", JobStorageKind.SqlServer);
        services.AddHangfire(hangfire =>
        {
            hangfire
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings();

            if (storage == JobStorageKind.InMemory)
            {
                // Production on a serverless database (docs/deployment.md): Hangfire's SQL storage polls every
                // second and would keep the database awake, using up its free monthly compute in days. The queue
                // lives in memory instead; what must survive a restart is the invoice's KSeF state in the database,
                // and ResumeKsefWorkHandler re-queues the work from it at startup.
                hangfire.UseInMemoryStorage();
                return;
            }

            hangfire.UseSqlServerStorage(connectionString, new SqlServerStorageOptions
            {
                SqlClientFactory = Microsoft.Data.SqlClient.SqlClientFactory.Instance,
                // Hangfire creates and upgrades its own tables (schema "HangFire"), separate from EF migrations.
                PrepareSchemaIfNecessary = true,
                QueuePollInterval = TimeSpan.Zero,
            });
        });

        if (storage == JobStorageKind.InMemory)
        {
            services.AddHostedService<ResumeKsefWorkOnStartup>();
        }

        services.AddHangfireServer(server =>
        {
            server.WorkerCount = Environment.ProcessorCount;
            // Delayed jobs (the next status check) are picked up every second instead of every 15 seconds.
            server.SchedulePollingInterval = TimeSpan.FromSeconds(1);
        });
        services.AddScoped<IBackgroundJobs, HangfireBackgroundJobs>();
    }

    private static void AddKsef(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KsefOptions>().BindConfiguration(KsefOptions.SectionName);
        // Needed in every environment, the fake too: invoices sent to it get a QR code like real ones.
        services.AddSingleton<IKsefVerificationLinks, KsefVerificationLinks>();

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

    private static void AddExchangeRates(IServiceCollection services)
    {
        services.AddOptions<NbpOptions>()
            .BindConfiguration(NbpOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IExchangeRates, NbpExchangeRates>((sp, http) =>
                http.BaseAddress = sp.GetRequiredService<IOptions<NbpOptions>>().Value.BaseAddress)
            .AddStandardResilienceHandler(resilience =>
            {
                // The user is waiting for "Issue": a few quick tries, then a clear message to try again.
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(15);
                resilience.Retry.MaxRetryAttempts = 2;
            });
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

        services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.SectionName);
        services.AddScoped<TokenService>();
        services.AddScoped<IAuthService, AuthService>();
    }
}
