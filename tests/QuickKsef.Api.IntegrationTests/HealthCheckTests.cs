using System.Net;

namespace QuickKsef.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class HealthCheckTests(QuickKsefApiFactory factory)
{
    [Fact]
    public async Task Health_endpoint_returns_200_when_database_is_reachable()
    {
        var client = factory.CreateApiClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
