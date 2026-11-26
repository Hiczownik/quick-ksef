using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace QuickKsef.Api.IntegrationTests.Auth;

/// <summary>
/// Runs the API with a tiny limit. No database is needed: the requests are invalid,
/// so they are counted by the rate limiter and then rejected by model validation.
/// </summary>
public sealed class LowRateLimitFactory : WebApplicationFactory<Program>
{
    public const int Limit = 3;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", "Server=unused;Database=unused");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-not-a-real-secret-0123456789");
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", Limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // No database here, so no background job server either.
        builder.UseSetting("BackgroundJobs:Enabled", "false");
    }
}

public class RateLimitTests(LowRateLimitFactory factory) : IClassFixture<LowRateLimitFactory>
{
    [Fact]
    public async Task Auth_endpoints_return_429_after_the_limit_is_reached()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        for (var i = 0; i < LowRateLimitFactory.Limit; i++)
        {
            var allowed = await client.PostAsJsonAsync("/api/auth/login", new { });
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/auth/login", new { });

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}
