using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;
using QuickKsef.Application.Contractors;
using QuickKsef.Domain.Common;

namespace QuickKsef.Infrastructure.VatWhiteList;

/// <summary>
/// Client for the "Biała lista" REST API: GET /api/search/nip/{nip}?date=yyyy-MM-dd.
/// Retries and timeouts come from the resilience handler registered with the HttpClient.
/// </summary>
internal sealed partial class VatWhiteListClient(
    HttpClient http,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<VatWhiteListOptions> options,
    ILogger<VatWhiteListClient> logger) : IVatWhiteList
{
    // The register works on Polish calendar days.
    private static readonly TimeZoneInfo PolandTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    public async Task<Result<VatSubject>> FindByNipAsync(Nip nip, CancellationToken cancellationToken)
    {
        var cacheKey = $"vat-white-list:{nip.Value}";
        if (cache.TryGetValue(cacheKey, out CachedLookup? cached))
        {
            return cached!.Subject is null ? VatWhiteListErrors.NotFound : cached.Subject;
        }

        var today = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), PolandTimeZone)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        SearchResponse? body;
        try
        {
            using var response = await http.GetAsync(
                new Uri($"api/search/nip/{nip.Value}?date={today}", UriKind.Relative), cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                LogErrorResponse((int)response.StatusCode, content);
                return VatWhiteListErrors.Unavailable;
            }

            body = await response.Content.ReadFromJsonAsync<SearchResponse>(cancellationToken);
        }
        catch (Exception exception) when (IsServiceFailure(exception, cancellationToken))
        {
            LogRequestFailed(exception);
            return VatWhiteListErrors.Unavailable;
        }

        var subject = body?.Result?.Subject is { } found ? ToVatSubject(found) : null;

        // "Not found" is cached as well: it's the answer, not a failure. Failures are never cached.
        cache.Set(cacheKey, new CachedLookup(subject), options.Value.CacheDuration);

        return subject is null ? VatWhiteListErrors.NotFound : subject;
    }

    private static bool IsServiceFailure(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        HttpRequestException or JsonException or TimeoutRejectedException or BrokenCircuitException => true,
        // A timeout, as opposed to the caller giving up on the request.
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };

    private static VatSubject ToVatSubject(Subject subject)
    {
        // Companies have a registered office ("residenceAddress"); sole traders have a business address instead.
        var (street, postalCode, city) = WhiteListAddress.Split(subject.ResidenceAddress ?? subject.WorkingAddress);

        var status = subject.StatusVat switch
        {
            "Czynny" => VatStatus.Active,
            "Zwolniony" => VatStatus.Exempt,
            _ => VatStatus.Other,
        };

        return new VatSubject(subject.Name, subject.Nip, status, street, postalCode, city);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "VAT white list returned HTTP {StatusCode}: {Content}")]
    private partial void LogErrorResponse(int statusCode, string content);

    [LoggerMessage(Level = LogLevel.Warning, Message = "VAT white list request failed")]
    private partial void LogRequestFailed(Exception exception);

    private sealed record CachedLookup(VatSubject? Subject);

    // Only the fields this app uses. The response has many more (REGON, KRS, bank accounts...).
    private sealed record SearchResponse(SearchResult? Result);

    private sealed record SearchResult(Subject? Subject);

    private sealed record Subject(
        string Name,
        string Nip,
        string? StatusVat,
        string? ResidenceAddress,
        string? WorkingAddress);
}
