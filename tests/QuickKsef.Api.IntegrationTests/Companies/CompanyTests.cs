using System.Net;
using System.Net.Http.Json;

namespace QuickKsef.Api.IntegrationTests.Companies;

[Collection(ApiTestGroup.Name)]
public class CompanyTests(QuickKsefApiFactory factory)
{
    private static readonly object ValidCompany = new
    {
        name = "Kowalski IT",
        nip = "526-025-02-74",
        street = "ul. Prosta 12/4",
        postalCode = "00-850",
        city = "Warszawa",
        bankAccount = "PL61 1090 1014 0000 0712 1981 2874",
    };

    [Fact]
    public async Task Get_returns_404_before_the_company_is_set_up()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.GetAsync("/api/company");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Put_creates_the_company_with_normalized_values()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var put = await client.PutAsJsonAsync("/api/company", ValidCompany);
        var get = await client.GetAsync("/api/company");

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var company = await get.Content.ReadFromJsonAsync<CompanyDto>();
        Assert.Equal("Kowalski IT", company!.Name);
        Assert.Equal("5260250274", company.Nip);
        Assert.Equal("61109010140000071219812874", company.BankAccount);
        Assert.Equal("PL", company.CountryCode);
    }

    [Fact]
    public async Task Second_put_updates_the_same_company()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var created = await (await client.PutAsJsonAsync("/api/company", ValidCompany)).Content.ReadFromJsonAsync<CompanyDto>();

        var updated = await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT sp. z o.o.",
            nip = "7680002466",
            street = "ul. Długa 1",
            postalCode = "31-147",
            city = "Kraków",
            bankAccount = (string?)null,
        });

        var company = await updated.Content.ReadFromJsonAsync<CompanyDto>();
        Assert.Equal(created!.Id, company!.Id);
        Assert.Equal("Kowalski IT sp. z o.o.", company.Name);
        Assert.Equal("Kraków", company.City);
        Assert.Null(company.BankAccount);
    }

    [Fact]
    public async Task Put_with_invalid_data_returns_400_with_field_errors()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT",
            nip = "1234567890",
            street = "ul. Prosta 12/4",
            postalCode = "00850",
            city = "Warszawa",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.Equivalent(new[] { "nip", "postalCode" }, problem!.Errors.Keys);
    }

    [Fact]
    public async Task Each_user_sees_only_their_own_company()
    {
        var alice = await factory.CreateAuthenticatedClientAsync();
        var bob = await factory.CreateAuthenticatedClientAsync();
        await alice.PutAsJsonAsync("/api/company", ValidCompany);

        var bobsView = await bob.GetAsync("/api/company");

        Assert.Equal(HttpStatusCode.NotFound, bobsView.StatusCode);
    }

    [Fact]
    public async Task Requires_login()
    {
        var anonymous = factory.CreateApiClient();

        var response = await anonymous.GetAsync("/api/company");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record CompanyDto(
        Guid Id, string Name, string Nip, string Street, string PostalCode, string City, string CountryCode, string? BankAccount);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
