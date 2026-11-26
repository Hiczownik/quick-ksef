using System.Net;

namespace QuickKsef.Api.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public class HealthCheckTests(QuickKsefApiFactory factory)
{
    [Theory]
    [InlineData("/health")]       // liveness: doesn't touch the database
    [InlineData("/health/ready")] // readiness: checks the database
    public async Task Health_endpoints_return_200(string path)
    {
        var response = await factory.CreateApiClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await factory.CreateApiClient().GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
    }
}
