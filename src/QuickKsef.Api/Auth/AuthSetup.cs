using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuickKsef.Infrastructure.Identity;

namespace QuickKsef.Api.Auth;

public static class RateLimitPolicies
{
    public const string Auth = "auth";

    public const string VatLookup = "vat-lookup";

    public const string Demo = "demo";
}

public static class AuthSetup
{
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured from the validated JwtOptions, so the API checks tokens with the same
        // issuer, audience and key that Infrastructure signs them with.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Value.Issuer,
                    ValidAudience = jwt.Value.Audience,
                    IssuerSigningKey = jwt.Value.CreateSigningKey(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        // Secure by default: every endpoint needs a logged-in user unless marked [AllowAnonymous].
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        var authRequestsPerMinute = configuration.GetValue("RateLimiting:AuthRequestsPerMinute", 10);
        var vatLookupsPerMinute = configuration.GetValue("RateLimiting:VatLookupsPerMinute", 10);
        var demoAccountsPerHour = configuration.GetValue("RateLimiting:DemoAccountsPerHour", 5);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Slows down password guessing and mass registration: a limit per client IP.
            options.AddPolicy(RateLimitPolicies.Auth, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = authRequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

            // The VAT register limits requests per day for the whole server, so one user
            // must not be able to use up the limit for everybody. A limit per user.
            options.AddPolicy(RateLimitPolicies.VatLookup, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = vatLookupsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

            // Each demo writes a year of sample data: a few per hour per IP is plenty for a visitor.
            options.AddPolicy(RateLimitPolicies.Demo, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = demoAccountsPerHour,
                        Window = TimeSpan.FromHours(1),
                        QueueLimit = 0,
                    }));
        });

        return services;
    }
}
