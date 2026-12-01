using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Api.IntegrationTests.Contractors;
using QuickKsef.Api.IntegrationTests.Invoices;
using QuickKsef.Application.Contractors;
using QuickKsef.Application.Invoices;
using QuickKsef.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace QuickKsef.Api.IntegrationTests;

/// <summary>
/// Starts the real API against a real PostgreSQL running in a throwaway Docker container, the same image as in
/// production (docker-compose.prod.yml).
/// One container is shared by every test in the "Api" collection.
/// </summary>
public sealed class QuickKsefApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string PostgresImage =
        "postgres:17.12-alpine3.24@sha256:f9cf3e1f0066f0eb0c48707d864f0ac5941e9ff454a072077d97a4d278d07d73";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder(PostgresImage).Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", _database.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-not-a-real-secret-0123456789");

        // All test requests come from the same in-memory "IP", so the per-IP limit must not get in the way.
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", "100000");
        builder.UseSetting("RateLimiting:VatLookupsPerMinute", "100000");
        builder.UseSetting("RateLimiting:DemoAccountsPerHour", "100000");

        // Tests never call the real government APIs.
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IVatWhiteList, FakeVatWhiteList>();
            services.AddSingleton<IExchangeRates, FakeExchangeRates>();
        });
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

    /// <summary>Registers a fresh user and returns a client that sends their access token.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = CreateApiClient();
        var credentials = new { email = $"user-{Guid.NewGuid():N}@example.com", password = "Correct-horse-1" };

        (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Registers a fresh user and returns their id, for tests that write to the database directly.</summary>
    public async Task<Guid> CreateUserAsync()
    {
        var response = await CreateApiClient().PostAsJsonAsync(
            "/api/auth/register", new { email = $"user-{Guid.NewGuid():N}@example.com", password = "Correct-horse-1" });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RegisteredResponse>())!.Id;
    }

    private sealed record LoginResponse(string AccessToken);

    private sealed record RegisteredResponse(Guid Id);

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
