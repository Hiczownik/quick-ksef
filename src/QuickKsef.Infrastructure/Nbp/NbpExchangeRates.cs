using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Nbp;

public sealed class NbpOptions
{
    public const string SectionName = "Nbp";

    /// <summary>https://api.nbp.pl/api/: NBP's public API, no key needed.</summary>
    [Required]
    public Uri BaseAddress { get; set; } = null!;
}

/// <summary>
/// NBP table A average rates: GET exchangerates/rates/a/{code}/{from}/{to}/, which lists the rate of every business
/// day in the range (404 when there's none). Retries and timeouts come from the HttpClient's resilience handler.
/// </summary>
internal sealed partial class NbpExchangeRates(HttpClient http, IMemoryCache cache, ILogger<NbpExchangeRates> logger)
    : IExchangeRates
{
    /// <summary>
    /// How far back to look for the last business day. Two weeks spans any run of Polish holidays and weekends
    /// (the longest, around Christmas and New Year, is five days without a table).
    /// </summary>
    private const int DaysToLookBack = 14;

    public async Task<Result<ExchangeRate>> LastBeforeAsync(string currency, DateOnly day, CancellationToken cancellationToken)
    {
        // A published rate for a past day never changes, so it's kept for the app's lifetime (a few bytes per day).
        var cacheKey = $"nbp:{currency}:{day:yyyy-MM-dd}";
        if (cache.TryGetValue(cacheKey, out ExchangeRate? cached))
        {
            return cached!;
        }

        var from = Format(day.AddDays(-DaysToLookBack));
        var to = Format(day.AddDays(-1));
        RatesResponse? body;
        try
        {
            using var response = await http.GetAsync(
                new Uri($"exchangerates/rates/a/{currency.ToLowerInvariant()}/{from}/{to}/?format=json", UriKind.Relative),
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                // No table in two weeks, or a currency NBP doesn't quote: nothing to retry.
                LogNoRate(currency, from, to);
                return ExchangeRateErrors.Unavailable;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogErrorResponse((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
                return ExchangeRateErrors.Unavailable;
            }

            body = await response.Content.ReadFromJsonAsync<RatesResponse>(cancellationToken);
        }
        catch (Exception exception) when (IsServiceFailure(exception, cancellationToken))
        {
            LogRequestFailed(exception);
            return ExchangeRateErrors.Unavailable;
        }

        // The last one is the latest: NBP lists the rates oldest first.
        var latest = body?.Rates?.LastOrDefault();
        if (latest is null || !DateOnly.TryParseExact(latest.EffectiveDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var effective))
        {
            LogNoRate(currency, from, to);
            return ExchangeRateErrors.Unavailable;
        }

        var rate = new ExchangeRate(currency, latest.Mid, latest.No, effective);
        cache.Set(cacheKey, rate);
        return rate;
    }

    private static string Format(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool IsServiceFailure(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        HttpRequestException or JsonException or TimeoutRejectedException or BrokenCircuitException => true,
        // A timeout, as opposed to the caller giving up on the request.
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        _ => false,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "NBP has no {Currency} rate between {From} and {To}")]
    private partial void LogNoRate(string currency, string from, string to);

    [LoggerMessage(Level = LogLevel.Warning, Message = "NBP API returned HTTP {StatusCode}: {Content}")]
    private partial void LogErrorResponse(int statusCode, string content);

    [LoggerMessage(Level = LogLevel.Warning, Message = "NBP API request failed")]
    private partial void LogRequestFailed(Exception exception);

    // {"table":"A","currency":"euro","code":"EUR","rates":[{"no":"230/A/NBP/2026","effectiveDate":"2026-11-26","mid":4.4802}]}
    private sealed record RatesResponse(List<Rate>? Rates);

    private sealed record Rate(string No, string EffectiveDate, decimal Mid);
}
