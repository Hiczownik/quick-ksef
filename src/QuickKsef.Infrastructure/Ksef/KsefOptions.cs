namespace QuickKsef.Infrastructure.Ksef;

public enum KsefEnvironment
{
    /// <summary>No network: an in-memory fake that accepts every invoice. For tests and offline work.</summary>
    Fake,

    /// <summary>The Ministry's TEST environment. Accepts self-signed certificates; data is shared and not legally binding.</summary>
    Test,

    /// <summary>Pre-production, configured like production.</summary>
    Demo,

    /// <summary>Real invoices with legal effect.</summary>
    Production,
}

public sealed class KsefOptions
{
    public const string SectionName = "Ksef";

    public KsefEnvironment Environment { get; set; } = KsefEnvironment.Fake;

    /// <summary>How long to wait between checks of an operation that KSeF processes asynchronously.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>How many checks before giving up on authentication or token activation (normally done in seconds).</summary>
    public int MaxPolls { get; set; } = 30;

    /// <summary>The API address of each environment, from the official documentation (srodowiska.md).</summary>
    public Uri BaseAddress => Environment switch
    {
        KsefEnvironment.Test => new Uri("https://api-test.ksef.mf.gov.pl/v2/"),
        KsefEnvironment.Demo => new Uri("https://api-demo.ksef.mf.gov.pl/v2/"),
        KsefEnvironment.Production => new Uri("https://api.ksef.mf.gov.pl/v2/"),
        _ => throw new InvalidOperationException("The fake KSeF client has no address."),
    };

    /// <summary>
    /// Where the QR verification codes point, per environment (kody-qr.md). The fake has none of its own; its links
    /// point at TEST, which won't know the invoice.
    /// </summary>
    public Uri VerificationAddress => Environment switch
    {
        KsefEnvironment.Demo => new Uri("https://qr-demo.ksef.mf.gov.pl/"),
        KsefEnvironment.Production => new Uri("https://qr.ksef.mf.gov.pl/"),
        _ => new Uri("https://qr-test.ksef.mf.gov.pl/"),
    };
}
