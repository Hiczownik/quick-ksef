using System.Text.Json.Serialization;
using Hangfire;
using QuickKsef.Api.Auth;
using QuickKsef.Api.Hosting;
using QuickKsef.Application;
using QuickKsef.Application.Common;
using QuickKsef.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiAuthentication(builder.Configuration);
builder.Services.AddReverseProxySupport(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

builder.Services.AddControllers()
    // Enums as text ("Active"), not numbers, so the API is readable and reordering an enum can't break clients.
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

// Every error response uses the RFC 9457 "problem details" format.
builder.Services.AddProblemDetails();

builder.Services.AddHealthChecks();

// Last: the registrations above add Data Protection's startup warm-up, which blocks startup on the database.
builder.Services.RemoveDataProtectionStartupWarmUp();

var app = builder.Build();

// First: everything after it (rate limits per IP, https checks) must see the client's real address and scheme.
app.UseForwardedHeaders();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();

    // Background jobs (KSeF sending, status checks) at /hangfire. Hangfire's default filter allows
    // only requests from this machine; AllowAnonymous just skips our JWT check for the dashboard pages.
    if (app.Configuration.GetValue("BackgroundJobs:Enabled", true))
    {
        app.MapHangfireDashboard("/hangfire").AllowAnonymous();
    }
}

// In production the reverse proxy (Caddy) terminates HTTPS and redirects HTTP; the app itself listens on HTTP only.
if (!app.Environment.IsProduction())
{
    app.UseHttpsRedirection();
}

// The built Angular app (production image only); before authentication, as its files are public.
app.UseDefaultFiles();
app.UseStaticFiles();

// Explicit, and after the static files: otherwise routing runs first, the app's catch-all route claims
// /main-….js too, and the static file middleware skips requests that already have an endpoint.
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthEndpoints();
app.MapSinglePageApp();

app.Run();

// Makes Program visible to WebApplicationFactory in the integration tests.
public partial class Program;
