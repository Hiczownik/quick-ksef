using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests.Auth;

/// <summary>"Try the demo": a fresh, private account with sample data, deleted after a day.</summary>
[Collection(ApiTestGroup.Name)]
public class DemoAccountTests(QuickKsefApiFactory factory)
{
    private static async Task<HttpClient> StartDemoAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/auth/demo", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await response.Content.ReadFromJsonAsync<TokenDto>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task Demo_logs_into_a_new_account_with_a_year_of_sample_data()
    {
        var client = await StartDemoAsync(factory.CreateApiClient());

        var me = await client.GetFromJsonAsync<MeDto>("/api/auth/me");
        Assert.True(me!.IsDemo);
        Assert.InRange(me.DemoExpiresAt!.Value, DateTimeOffset.UtcNow.AddHours(23), DateTimeOffset.UtcNow.AddHours(25));

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard");
        Assert.True(dashboard!.Months.Count(m => m.Net != 0) >= 10);
        Assert.True(dashboard.Overdue.Count > 0);
        Assert.Equal(1, dashboard.Drafts);

        var company = await client.GetFromJsonAsync<CompanyDto>("/api/company");
        Assert.Equal("Kowalska Software sp. z o.o.", company!.Name);
    }

    [Fact]
    public async Task Every_visitor_gets_their_own_account()
    {
        var first = await StartDemoAsync(factory.CreateApiClient());
        var second = await StartDemoAsync(factory.CreateApiClient());
        var draft = (await first.GetFromJsonAsync<PageDto>("/api/invoices?status=Draft"))!.Items.Single();

        (await first.DeleteAsync($"/api/invoices/{draft.Id}")).EnsureSuccessStatusCode();

        Assert.NotEqual(
            (await first.GetFromJsonAsync<MeDto>("/api/auth/me"))!.Id,
            (await second.GetFromJsonAsync<MeDto>("/api/auth/me"))!.Id);
        Assert.Single((await second.GetFromJsonAsync<PageDto>("/api/invoices?status=Draft"))!.Items);
    }

    [Fact]
    public async Task Expired_demo_accounts_are_deleted_with_their_data_when_the_next_demo_starts()
    {
        var old = await StartDemoAsync(factory.CreateApiClient());
        var oldId = (await old.GetFromJsonAsync<MeDto>("/api/auth/me"))!.Id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
            await db.Users.Where(u => u.Id == oldId)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.DemoExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        await StartDemoAsync(factory.CreateApiClient());

        using var check = factory.Services.CreateScope();
        var database = check.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
        Assert.False(await database.Users.AnyAsync(u => u.Id == oldId));
        Assert.False(await database.Invoices.AnyAsync(i => i.OwnerId == oldId)); // corrections included
        Assert.False(await database.Contractors.AnyAsync(c => c.OwnerId == oldId));
    }

    [Fact]
    public async Task Demo_is_refused_when_too_many_are_active()
    {
        // A second host: without background jobs, as Hangfire keeps its storage in a static that this host would
        // replace and then dispose, breaking the shared host's jobs for the tests after this one.
        using var full = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Demo:MaxActiveAccounts", "0")
            .UseSetting("BackgroundJobs:Enabled", "false"));

        var response = await full.CreateClient().PostAsync("/api/auth/demo", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Real_accounts_are_not_demo_accounts()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var me = await client.GetFromJsonAsync<MeDto>("/api/auth/me");

        Assert.False(me!.IsDemo);
        Assert.Null(me.DemoExpiresAt);
    }

    private sealed record TokenDto(string AccessToken);

    private sealed record MeDto(Guid Id, string Email, DateTimeOffset? DemoExpiresAt, bool IsDemo);

    private sealed record MonthDto(decimal Net);

    private sealed record TotalDto(int Count);

    private sealed record DashboardDto(List<MonthDto> Months, TotalDto Overdue, int Drafts);

    private sealed record CompanyDto(string Name);

    private sealed record SummaryDto(Guid Id);

    private sealed record PageDto(List<SummaryDto> Items);
}
