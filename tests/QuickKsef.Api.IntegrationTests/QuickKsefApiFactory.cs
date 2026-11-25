using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Infrastructure.Persistence;
using Testcontainers.MsSql;

namespace QuickKsef.Api.IntegrationTests;

/// <summary>
/// Starts the real API against a real SQL Server running in a throwaway Docker container.
/// One container is shared by every test in the "Api" collection.
/// </summary>
public sealed class QuickKsefApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _database = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", _database.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-not-a-real-secret-0123456789");

        // All test requests come from the same in-memory "IP", so the per-IP limit must not get in the way.
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", "100000");
    }

    /// <summary>
    /// A client over HTTPS (the refresh cookie is Secure) that doesn't store cookies,
    /// so each test decides exactly which cookie it sends.
    /// </summary>
    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
    });

    public async Task InitializeAsync()
    {
        await _database.StartAsync();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
        await db.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<QuickKsefApiFactory>
{
    public const string Name = "Api";
}
