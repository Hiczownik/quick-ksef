using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Ksef;
using QuickKsef.Infrastructure.Ksef.Api;

namespace QuickKsef.Infrastructure.Tests.Ksef;

/// <summary>The KSeF flows against a fake server: request order, encryption, polling, caching, errors.</summary>
public sealed class KsefClientTests : IDisposable
{
    private const string Challenge = "20261126-CR-0000000001-0000000001-01";
    private const long TimestampMs = 1795689000000;
    private const string KsefToken = "20261126-EC-TOKEN|nip-5260250274|0123456789abcdef";
    private const string AccessToken = "access-jwt";
    private const string AuthToken = "authentication-jwt";
    private const string AuthReference = "20261126-AU-0000000001-0000000001-01";
    private const string SessionReference = "20261126-SO-0000000001-0000000001-01";
    private const string InvoiceReference = "20261126-EE-0000000001-0000000001-01";
    private const int InProgress = 100;
    private const int Success = 200;
    private const int InvalidToken = 450;

    private static readonly Nip SellerNip = Nip.Create("5260250274").Value;
    private static readonly KsefCredentials Credentials = new(SellerNip, KsefToken);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly FakeKsefServer _server = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly HttpClient _http;
    private readonly KsefClient _client;

    public KsefClientTests()
    {
        var options = Options.Create(new KsefOptions { Environment = KsefEnvironment.Test, PollInterval = TimeSpan.Zero });
        _http = new HttpClient(_server) { BaseAddress = options.Value.BaseAddress };
        var api = new KsefApi(_http);
        var encryption = new KsefEncryption(api, _cache, TimeProvider.System);
        var authenticator = new KsefAuthenticator(api, encryption, _cache, TimeProvider.System, options);
        _client = new KsefClient(api, authenticator, encryption, TimeProvider.System, options);

        _server
            .On("POST auth/challenge", new { challenge = Challenge, timestamp = DateTimeOffset.UtcNow, timestampMs = TimestampMs, clientIp = "127.0.0.1" })
            .On("POST auth/ksef-token", AuthStarted())
            .On($"GET auth/{AuthReference}", AuthStatus(InProgress, "Uwierzytelnianie w toku"), AuthStatus(Success, "Uwierzytelnianie zakończone sukcesem"))
            .On("POST auth/token/redeem", new
            {
                accessToken = new { token = AccessToken, validUntil = DateTimeOffset.UtcNow.AddMinutes(15) },
                refreshToken = new { token = "refresh-jwt", validUntil = DateTimeOffset.UtcNow.AddDays(7) },
            })
            .On("POST sessions/online", new { referenceNumber = SessionReference, validUntil = DateTimeOffset.UtcNow.AddHours(12) })
            .On($"POST sessions/online/{SessionReference}/invoices", new { referenceNumber = InvoiceReference })
            .On($"POST sessions/online/{SessionReference}/close", HttpStatusCode.NoContent);
    }

    private static object AuthStarted() => new
    {
        referenceNumber = AuthReference,
        authenticationToken = new { token = AuthToken, validUntil = DateTimeOffset.UtcNow.AddMinutes(5) },
    };

    private static object AuthStatus(int code, string description, params string[] details) =>
        new { status = new { code, description, details } };

    private byte[] DecryptWithMinistryKey(string base64) =>
        _server.MinistryKey.Decrypt(Convert.FromBase64String(base64), RSAEncryptionPadding.OaepSHA256);

    [Fact]
    public async Task Token_authentication_encrypts_token_and_challenge_timestamp_and_waits_for_success()
    {
        await _client.SendInvoiceAsync(Credentials, "<Faktura/>"u8.ToArray(), CancellationToken.None);

        using var request = JsonDocument.Parse(_server.BodyOf("POST auth/ksef-token"));
        var root = request.RootElement;
        Assert.Equal(Challenge, root.GetProperty("challenge").GetString());
        Assert.Equal("5260250274", root.GetProperty("contextIdentifier").GetProperty("value").GetString());
        Assert.Equal("token-key", root.GetProperty("publicKeyId").GetString());
        var decrypted = Encoding.UTF8.GetString(DecryptWithMinistryKey(root.GetProperty("encryptedToken").GetString()!));
        Assert.Equal($"{KsefToken}|{TimestampMs}", decrypted);

        // Polled while "in progress", then redeemed with the temporary authentication token.
        Assert.Equal(2, _server.Count($"GET auth/{AuthReference}"));
        Assert.Equal(AuthToken, _server.Requests.Single(r => r.Route == "POST auth/token/redeem").Authorization);
    }

    [Fact]
    public async Task Access_token_is_reused_until_it_expires()
    {
        await _client.SendInvoiceAsync(Credentials, "<Faktura/>"u8.ToArray(), CancellationToken.None);
        await _client.SendInvoiceAsync(Credentials, "<Faktura/>"u8.ToArray(), CancellationToken.None);

        Assert.Equal(1, _server.Count("POST auth/challenge"));
        Assert.All(_server.Requests.Where(r => r.Route.StartsWith("POST sessions", StringComparison.Ordinal)),
            r => Assert.Equal(AccessToken, r.Authorization));
    }

    [Fact]
    public async Task Sends_the_invoice_encrypted_with_a_session_key_and_closes_the_session()
    {
        var xml = Encoding.UTF8.GetBytes("<Faktura>Książka</Faktura>");

        var submission = await _client.SendInvoiceAsync(Credentials, xml, CancellationToken.None);

        Assert.Equal(new KsefSubmission(SessionReference, InvoiceReference), submission);

        using var session = JsonDocument.Parse(_server.BodyOf("POST sessions/online"));
        var formCode = session.RootElement.GetProperty("formCode");
        Assert.Equal("FA (3)", formCode.GetProperty("systemCode").GetString());
        Assert.Equal("1-0E", formCode.GetProperty("schemaVersion").GetString());
        var encryption = session.RootElement.GetProperty("encryption");
        var aesKey = DecryptWithMinistryKey(encryption.GetProperty("encryptedSymmetricKey").GetString()!);
        var iv = Convert.FromBase64String(encryption.GetProperty("initializationVector").GetString()!);
        Assert.Equal(32, aesKey.Length);

        using var sent = JsonDocument.Parse(_server.BodyOf($"POST sessions/online/{SessionReference}/invoices"));
        var encrypted = Convert.FromBase64String(sent.RootElement.GetProperty("encryptedInvoiceContent").GetString()!);
        using var aes = Aes.Create();
        aes.Key = aesKey;
        Assert.Equal(xml, aes.DecryptCbc(encrypted, iv, PaddingMode.PKCS7));
        Assert.Equal(Convert.ToBase64String(SHA256.HashData(xml)), sent.RootElement.GetProperty("invoiceHash").GetString());
        Assert.Equal(xml.Length, sent.RootElement.GetProperty("invoiceSize").GetInt64());
        Assert.Equal(Convert.ToBase64String(SHA256.HashData(encrypted)), sent.RootElement.GetProperty("encryptedInvoiceHash").GetString());

        Assert.Equal(1, _server.Count($"POST sessions/online/{SessionReference}/close"));
    }

    [Fact]
    public async Task Failed_authentication_reports_ksefs_reason()
    {
        _server.On($"GET auth/{AuthReference}", AuthStatus(InvalidToken, "Uwierzytelnianie zakończone niepowodzeniem", "Token unieważniony"));

        var error = await Assert.ThrowsAsync<KsefException>(
            () => _client.SendInvoiceAsync(Credentials, "<Faktura/>"u8.ToArray(), CancellationToken.None));

        Assert.Contains("450", error.Message, StringComparison.Ordinal);
        Assert.Contains("Token unieważniony", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(KsefToken, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Http_errors_become_ksef_exceptions_with_the_response_body()
    {
        _server.On("POST sessions/online", HttpStatusCode.BadRequest);

        await Assert.ThrowsAsync<KsefException>(
            () => _client.SendInvoiceAsync(Credentials, "<Faktura/>"u8.ToArray(), CancellationToken.None));
    }

    [Theory]
    [InlineData(100, KsefInvoiceState.Processing)]
    [InlineData(150, KsefInvoiceState.Processing)]
    [InlineData(200, KsefInvoiceState.Accepted)]
    [InlineData(440, KsefInvoiceState.Rejected)] // duplicate
    [InlineData(450, KsefInvoiceState.Rejected)] // semantic error
    public void Maps_invoice_status_codes(int code, KsefInvoiceState expected)
    {
        var status = KsefClient.ToStatus(new InvoiceStatusResponse(
            InvoiceReference, code == Success ? "5265877635-20250826-0100001AF629-AF" : null, new StatusInfo(code, "x", null)));

        Assert.Equal(expected, status.State);
        Assert.Equal(expected == KsefInvoiceState.Accepted, status.KsefNumber is not null);
    }

    [Fact]
    public async Task Test_tokens_are_only_created_on_the_test_environment()
    {
        var production = new KsefClient(
            null!, null!, null!, TimeProvider.System, Options.Create(new KsefOptions { Environment = KsefEnvironment.Production }));

        Assert.False(production.CanCreateTestTokens);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => production.CreateTestTokenAsync(SellerNip, CancellationToken.None));
    }

    public void Dispose()
    {
        _http.Dispose();
        _cache.Dispose();
        _server.Dispose();
    }
}

public class FakeKsefClientTests
{
    [Fact]
    public async Task Accepts_every_invoice_with_a_valid_ksef_number_of_the_seller()
    {
        var client = new FakeKsefClient(TimeProvider.System);
        var credentials = new KsefCredentials(Nip.Create("5260250274").Value, "token");

        var submission = await client.SendInvoiceAsync(credentials, [], CancellationToken.None);
        var status = await client.GetInvoiceStatusAsync(credentials, submission, CancellationToken.None);

        Assert.Equal(KsefInvoiceState.Accepted, status.State);
        Assert.True(KsefNumber.Create(status.KsefNumber).IsSuccess);
        Assert.StartsWith("5260250274-", status.KsefNumber, StringComparison.Ordinal);
    }
}
