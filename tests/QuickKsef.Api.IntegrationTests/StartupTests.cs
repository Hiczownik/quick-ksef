using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace QuickKsef.Api.IntegrationTests;

/// <summary>
/// Startup must not need the database: in production it's serverless and may be paused for a minute,
/// and the container's health check would fail meanwhile (docs/decisions.md).
/// </summary>
public class StartupTests(SinglePageAppFactory factory) : IClassFixture<SinglePageAppFactory>
{
    [Fact]
    public void Data_protection_does_not_load_its_keys_from_the_database_at_startup()
    {
        var hostedServices = factory.Services.GetServices<IHostedService>().Select(s => s.GetType().Name);

        Assert.DoesNotContain("DataProtectionHostedService", hostedServices);
    }

    [Fact]
    public async Task App_answers_health_checks_while_the_database_is_unreachable()
    {
        // This host's connection string points at a server that doesn't exist.
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}
