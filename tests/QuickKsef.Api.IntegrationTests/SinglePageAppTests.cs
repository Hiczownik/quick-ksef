using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace QuickKsef.Api.IntegrationTests;

/// <summary>
/// The production image serves the built Angular app from wwwroot. This host gets a small stand-in wwwroot;
/// no database is needed. Regression test: the app's catch-all route once answered main.js with index.html.
/// </summary>
public sealed class SinglePageAppFactory : WebApplicationFactory<Program>
{
    public const string IndexHtml = "<!doctype html><title>QuickKsef</title>";
    public const string MainJs = "console.log('app');";

    private readonly string _webRoot = Directory.CreateTempSubdirectory("quickksef-wwwroot-").FullName;

    public SinglePageAppFactory()
    {
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), IndexHtml);
        File.WriteAllText(Path.Combine(_webRoot, "main-ABC123.js"), MainJs);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseWebRoot(_webRoot);
        builder.UseSetting("ConnectionStrings:Database", "Server=unused;Database=unused");
        builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-not-a-real-secret-0123456789");
        builder.UseSetting("BackgroundJobs:Enabled", "false");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // WebApplicationFactory can dispose twice (sync and async): the second time the folder is already gone.
        if (Directory.Exists(_webRoot))
        {
            Directory.Delete(_webRoot, recursive: true);
        }
    }
}

public class SinglePageAppTests(SinglePageAppFactory factory) : IClassFixture<SinglePageAppFactory>
{
    [Theory]
    [InlineData("/")]
    [InlineData("/invoices/0195f3a2-0000-7000-8000-000000000001")] // a deep link reloaded in the browser
    public async Task App_pages_get_index_html(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SinglePageAppFactory.IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Script_files_are_served_as_scripts()
    {
        var response = await factory.CreateClient().GetAsync("/main-ABC123.js");

        Assert.Equal(SinglePageAppFactory.MainJs, await response.Content.ReadAsStringAsync());
        Assert.Equal("text/javascript", response.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("/missing.js")]   // a file that doesn't exist is a 404, not the app
    [InlineData("/api/unknown")] // the API never answers with the app's HTML
    public async Task Other_paths_do_not_get_the_app(string path)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
