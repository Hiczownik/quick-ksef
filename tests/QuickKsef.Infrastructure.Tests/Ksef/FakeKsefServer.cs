using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace QuickKsef.Infrastructure.Tests.Ksef;

/// <summary>
/// Plays the KSeF API for offline tests: answers by "METHOD path", records every request with its body,
/// and publishes a test RSA key as "the Ministry's key", so tests can decrypt what the client encrypted.
/// </summary>
internal sealed class FakeKsefServer : HttpMessageHandler, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Queue<Func<HttpResponseMessage>>> _routes = [];

    public FakeKsefServer()
    {
        MinistryKey = RSA.Create(2048);
        var request = new CertificateRequest("CN=Ministerstwo Finansów (test)", MinistryKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var der = Convert.ToBase64String(certificate.Export(X509ContentType.Cert));

        // Cast to object: otherwise "params" would spread the array into two separate responses.
        On("GET security/public-key-certificates", (object)new object[]
        {
            new { certificate = der, publicKeyId = "token-key", validFrom = DateTimeOffset.UtcNow.AddDays(-1), validTo = DateTimeOffset.UtcNow.AddDays(1), usage = new[] { "KsefTokenEncryption" } },
            new { certificate = der, publicKeyId = "session-key", validFrom = DateTimeOffset.UtcNow.AddDays(-1), validTo = DateTimeOffset.UtcNow.AddDays(1), usage = new[] { "SymmetricKeyEncryption" } },
        });
    }

    /// <summary>The private key behind the published "Ministry" certificate.</summary>
    public RSA MinistryKey { get; }

    public List<(string Route, string? Body, string? Authorization)> Requests { get; } = [];

    /// <summary>Queues responses for a route; the last one keeps answering once the others are used up.</summary>
    public FakeKsefServer On(string route, params object[] bodies)
    {
        var queue = new Queue<Func<HttpResponseMessage>>();
        foreach (var body in bodies)
        {
            queue.Enqueue(() => body is HttpStatusCode status
                ? new HttpResponseMessage(status)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json"),
                });
        }
        _routes[route] = queue;
        return this;
    }

    public int Count(string route) => Requests.Count(r => r.Route == route);

    public string BodyOf(string route) => Requests.Last(r => r.Route == route).Body ?? string.Empty;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var route = $"{request.Method} {request.RequestUri!.AbsolutePath.TrimStart('/').Replace("v2/", string.Empty, StringComparison.Ordinal)}";
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((route, body, request.Headers.Authorization?.Parameter));

        if (!_routes.TryGetValue(route, out var responses) || responses.Count == 0)
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent($"No fake route for {route}") };
        }

        return responses.Count > 1 ? responses.Dequeue()() : responses.Peek()();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            MinistryKey.Dispose();
        }
        base.Dispose(disposing);
    }
}
