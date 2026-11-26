using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using QuickKsef.Application.Ksef;

namespace QuickKsef.Infrastructure.Ksef.Api;

/// <summary>
/// The KSeF API 2.0 endpoints this app uses, one method each. No logic here: just HTTP, JSON and errors.
/// The flows (authentication, sending) are in <see cref="KsefAuthenticator"/> and <see cref="KsefClient"/>.
/// </summary>
internal sealed class KsefApi(HttpClient http)
{
    public Task<ChallengeResponse> GetChallengeAsync(CancellationToken cancellationToken) =>
        SendAsync<ChallengeResponse>(HttpMethod.Post, "auth/challenge", null, null, cancellationToken);

    public Task<AuthenticationInitResponse> AuthenticateWithXadesAsync(string signedXml, CancellationToken cancellationToken) =>
        SendAsync<AuthenticationInitResponse>(
            HttpMethod.Post,
            "auth/xades-signature",
            new StringContent(signedXml, new UTF8Encoding(false), "application/xml"),
            null,
            cancellationToken);

    public Task<AuthenticationInitResponse> AuthenticateWithTokenAsync(
        TokenAuthenticationRequest request, CancellationToken cancellationToken) =>
        SendAsync<AuthenticationInitResponse>(HttpMethod.Post, "auth/ksef-token", JsonContent.Create(request), null, cancellationToken);

    /// <param name="authenticationToken">The temporary token from the authentication start, not an access token.</param>
    public Task<AuthenticationStatusResponse> GetAuthenticationStatusAsync(
        string referenceNumber, string authenticationToken, CancellationToken cancellationToken) =>
        SendAsync<AuthenticationStatusResponse>(
            HttpMethod.Get, $"auth/{Escape(referenceNumber)}", null, authenticationToken, cancellationToken);

    public Task<AuthenticationTokensResponse> RedeemTokensAsync(string authenticationToken, CancellationToken cancellationToken) =>
        SendAsync<AuthenticationTokensResponse>(HttpMethod.Post, "auth/token/redeem", null, authenticationToken, cancellationToken);

    public Task<IReadOnlyList<PublicKeyCertificate>> GetPublicKeyCertificatesAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<PublicKeyCertificate>>(
            HttpMethod.Get, "security/public-key-certificates", null, null, cancellationToken);

    public Task<GenerateTokenResponse> GenerateTokenAsync(
        GenerateTokenRequest request, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<GenerateTokenResponse>(HttpMethod.Post, "tokens", JsonContent.Create(request), accessToken, cancellationToken);

    public Task<TokenStatusResponse> GetTokenStatusAsync(
        string referenceNumber, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<TokenStatusResponse>(HttpMethod.Get, $"tokens/{Escape(referenceNumber)}", null, accessToken, cancellationToken);

    public Task<OpenOnlineSessionResponse> OpenOnlineSessionAsync(
        OpenOnlineSessionRequest request, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<OpenOnlineSessionResponse>(
            HttpMethod.Post, "sessions/online", JsonContent.Create(request), accessToken, cancellationToken);

    public Task<SendInvoiceResponse> SendInvoiceAsync(
        string sessionReferenceNumber, SendInvoiceRequest request, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<SendInvoiceResponse>(
            HttpMethod.Post,
            $"sessions/online/{Escape(sessionReferenceNumber)}/invoices",
            JsonContent.Create(request),
            accessToken,
            cancellationToken);

    public async Task CloseOnlineSessionAsync(
        string sessionReferenceNumber, string accessToken, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(
            HttpMethod.Post, $"sessions/online/{Escape(sessionReferenceNumber)}/close", null, accessToken, cancellationToken);
    }

    public Task<InvoiceStatusResponse> GetInvoiceStatusAsync(
        string sessionReferenceNumber, string invoiceReferenceNumber, string accessToken, CancellationToken cancellationToken) =>
        SendAsync<InvoiceStatusResponse>(
            HttpMethod.Get,
            $"sessions/{Escape(sessionReferenceNumber)}/invoices/{Escape(invoiceReferenceNumber)}",
            null,
            accessToken,
            cancellationToken);

    public async Task<byte[]> GetInvoiceUpoAsync(
        string sessionReferenceNumber, string invoiceReferenceNumber, string accessToken, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(
            HttpMethod.Get,
            $"sessions/{Escape(sessionReferenceNumber)}/invoices/{Escape(invoiceReferenceNumber)}/upo",
            null,
            accessToken,
            cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private static string Escape(string pathSegment) => Uri.EscapeDataString(pathSegment);

    private async Task<TResponse> SendAsync<TResponse>(
        HttpMethod method, string path, HttpContent? content, string? bearerToken, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(method, path, content, bearerToken, cancellationToken);
        try
        {
            return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken)
                ?? throw new KsefException($"KSeF returned an empty response to {method} {path}.");
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new KsefException($"KSeF returned an unexpected response to {method} {path}.", exception);
        }
    }

    /// <summary>Sends the request; any non-success status becomes a <see cref="KsefException"/> with KSeF's own message.</summary>
    private async Task<HttpResponseMessage> SendRawAsync(
        HttpMethod method, string path, HttpContent? content, string? bearerToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (bearerToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            || exception is Polly.Timeout.TimeoutRejectedException
            || exception is Polly.CircuitBreaker.BrokenCircuitException)
        {
            throw new KsefException($"KSeF could not be reached ({method} {path}).", exception);
        }

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var status = (int)response.StatusCode;
            response.Dispose();
            // KSeF's error bodies describe the problem (codes like 21405) and never contain our secrets.
            throw new KsefException($"KSeF returned HTTP {status} for {method} {path}: {body}");
        }

        return response;
    }
}
