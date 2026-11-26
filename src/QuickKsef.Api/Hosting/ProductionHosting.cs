using System.Net;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using QuickKsef.Infrastructure.Jobs;

namespace QuickKsef.Api.Hosting;

/// <summary>
/// How the app runs behind the reverse proxy and serves the Angular app (docs/deployment.md).
/// </summary>
public static class ProductionHosting
{
    /// <summary>
    /// The proxy in front of the app (Caddy) sets X-Forwarded-For and X-Forwarded-Proto. They are trusted only
    /// from the addresses in ForwardedHeaders:KnownProxies; anyone else could fake their IP and dodge the rate limits.
    /// </summary>
    public static IServiceCollection AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        var proxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });
        return services;
    }

    /// <summary>
    /// Security headers for every response. The CSP allows only this site's own scripts; styles may be inline
    /// (Angular and Angular Material add them at runtime), fonts come from Google Fonts (index.html).
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers.ContentSecurityPolicy =
                "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
                "font-src https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self'; " +
                "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";
            await next();
        });

    /// <summary>
    /// The built Angular app in wwwroot (the Docker image puts it there): files as they are, and index.html for
    /// any other path that isn't the API, so a reload on /invoices/123 opens the app instead of a 404.
    /// Without a wwwroot (development, tests) nothing is mapped: the Angular dev server serves the app there.
    /// </summary>
    public static WebApplication MapSinglePageApp(this WebApplication app)
    {
        if (!app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists)
        {
            return app;
        }

        // nonfile: paths that look like files (main.js) are never answered with index.html; the regex keeps the
        // API's unknown paths a JSON 404/401 instead of an HTML page.
        app.MapFallbackToFile("{*path:nonfile:regex(^(?!api/|health).*$)}", "index.html").AllowAnonymous();
        return app;
    }

    /// <summary>
    /// /health: is the process alive? Doesn't touch the database, so uptime monitors and the container's health
    /// check don't keep a serverless database awake. /health/ready: can it serve requests (database included)?
    /// </summary>
    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(HealthTags.Ready),
        }).AllowAnonymous();
        return app;
    }
}
