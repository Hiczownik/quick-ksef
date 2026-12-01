using System.Net;
using System.Net.Http.Json;

namespace QuickKsef.Api.IntegrationTests.Contractors;

[Collection(ApiTestGroup.Name)]
public class ContractorTests(QuickKsefApiFactory factory)
{
    private static object NewContractor(string name = "Nowak Sp. z o.o.", string nip = "768-000-24-66") => new
    {
        name,
        nip,
        street = "ul. Długa 1",
        postalCode = "31-147",
        city = "Kraków",
    };

    [Fact]
    public async Task Create_returns_201_with_location_and_normalized_nip()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/contractors", NewContractor());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<ContractorDto>();
        Assert.Equal("7680002466", created!.Nip);
        Assert.Equal($"/api/contractors/{created.Id}", response.Headers.Location!.AbsolutePath);

        var fetched = await client.GetFromJsonAsync<ContractorDto>(response.Headers.Location);
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task Create_with_invalid_data_returns_400_with_field_errors()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/contractors", new { name = "Nowak", nip = "7680002467" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.Equivalent(new[] { "nip", "street", "postalCode", "city" }, problem!.Errors.Keys);
    }

    [Fact]
    public async Task Same_nip_twice_returns_409_even_when_formatted_differently()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        await client.PostAsJsonAsync("/api/contractors", NewContractor(nip: "7680002466"));

        var duplicate = await client.PostAsJsonAsync("/api/contractors", NewContractor(nip: "PL 768-000-24-66"));

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var problem = await duplicate.Content.ReadFromJsonAsync<ProblemDto>();
        Assert.Equal("Contractor.DuplicateNip", problem!.Code);
    }

    [Fact]
    public async Task Different_users_can_have_the_same_contractor()
    {
        var alice = await factory.CreateAuthenticatedClientAsync();
        var bob = await factory.CreateAuthenticatedClientAsync();

        var first = await alice.PostAsJsonAsync("/api/contractors", NewContractor());
        var second = await bob.PostAsJsonAsync("/api/contractors", NewContractor());

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task Update_changes_the_contractor()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var created = await CreateAsync(client, NewContractor());

        var response = await client.PutAsJsonAsync($"/api/contractors/{created.Id}", NewContractor(name: "Nowak S.A."));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await client.GetFromJsonAsync<ContractorDto>($"/api/contractors/{created.Id}");
        Assert.Equal("Nowak S.A.", updated!.Name);
    }

    [Fact]
    public async Task Update_to_the_nip_of_another_contractor_returns_409()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        await CreateAsync(client, NewContractor(nip: "7680002466"));
        var other = await CreateAsync(client, NewContractor(nip: "1111111111"));

        var response = await client.PutAsJsonAsync($"/api/contractors/{other.Id}", NewContractor(nip: "7680002466"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_the_contractor()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var created = await CreateAsync(client, NewContractor());

        var delete = await client.DeleteAsync($"/api/contractors/{created.Id}");
        var get = await client.GetAsync($"/api/contractors/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Another_users_contractor_looks_like_it_does_not_exist()
    {
        var alice = await factory.CreateAuthenticatedClientAsync();
        var bob = await factory.CreateAuthenticatedClientAsync();
        var alicesContractor = await CreateAsync(alice, NewContractor());
        var url = $"/api/contractors/{alicesContractor.Id}";

        var get = await bob.GetAsync(url);
        var put = await bob.PutAsJsonAsync(url, NewContractor(name: "Hijacked"));
        var delete = await bob.DeleteAsync(url);
        var list = await bob.GetFromJsonAsync<PageDto>("/api/contractors");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal(0, list!.TotalCount);
        Assert.Equal("Nowak Sp. z o.o.", (await alice.GetFromJsonAsync<ContractorDto>(url))!.Name);
    }

    [Fact]
    public async Task List_is_sorted_by_name_and_paged()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        await CreateAsync(client, NewContractor(name: "Charlie", nip: "1111111111"));
        await CreateAsync(client, NewContractor(name: "Alfa", nip: "2222222222"));
        await CreateAsync(client, NewContractor(name: "Bravo", nip: "7680002466"));

        var firstPage = await client.GetFromJsonAsync<PageDto>("/api/contractors?page=1&pageSize=2");
        var secondPage = await client.GetFromJsonAsync<PageDto>("/api/contractors?page=2&pageSize=2");

        Assert.Equal(["Alfa", "Bravo"], firstPage!.Items.Select(c => c.Name));
        Assert.Equal(["Charlie"], secondPage!.Items.Select(c => c.Name));
        Assert.Equal(3, firstPage.TotalCount);
    }

    [Theory]
    [InlineData("rav", "Bravo")]       // part of the name
    [InlineData("BRAV", "Bravo")]      // any case: PostgreSQL compares text case-sensitively unless told not to
    [InlineData("768-000-24-66", "Bravo")] // full NIP in any format
    public async Task List_can_be_searched(string search, string expectedName)
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        await CreateAsync(client, NewContractor(name: "Alfa", nip: "1111111111"));
        await CreateAsync(client, NewContractor(name: "Bravo", nip: "7680002466"));

        var page = await client.GetFromJsonAsync<PageDto>($"/api/contractors?search={Uri.EscapeDataString(search)}");

        Assert.Equal([expectedName], page!.Items.Select(c => c.Name));
    }

    [Fact]
    public async Task Lookup_fills_in_the_data_from_the_vat_register()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var subject = await client.GetFromJsonAsync<VatSubjectDto>("/api/contractors/lookup?nip=526-025-02-74");

        Assert.Equal(
            new VatSubjectDto("MINISTERSTWO FINANSÓW", "5260250274", "Active", "ŚWIĘTOKRZYSKA 12", "00-916", "WARSZAWA"),
            subject);
    }

    [Theory]
    [InlineData("1111111111", HttpStatusCode.NotFound)]
    [InlineData("1234567890", HttpStatusCode.BadRequest)]
    [InlineData(FakeVatWhiteList.OutageNip, HttpStatusCode.ServiceUnavailable)]
    public async Task Lookup_reports_problems(string nip, HttpStatusCode expected)
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.GetAsync($"/api/contractors/lookup?nip={nip}");

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/contractors")]
    [InlineData("/api/contractors/lookup?nip=5260250274")]
    public async Task Requires_login(string url)
    {
        var response = await factory.CreateApiClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<ContractorDto> CreateAsync(HttpClient client, object contractor)
    {
        var response = await client.PostAsJsonAsync("/api/contractors", contractor);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ContractorDto>())!;
    }

    private sealed record ContractorDto(
        Guid Id, string Name, string Nip, string Street, string PostalCode, string City, string CountryCode);

    private sealed record PageDto(List<ContractorDto> Items, int Page, int PageSize, int TotalCount);

    private sealed record VatSubjectDto(
        string Name, string Nip, string Status, string? Street, string? PostalCode, string? City);

    private sealed record ProblemDto(string Code);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
