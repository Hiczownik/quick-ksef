namespace QuickKsef.Domain.Invoices;

/// <summary>A Polish VAT rate, identified by the code used on invoices and in KSeF.</summary>
public sealed record VatRate
{
    public static readonly VatRate Rate23 = new("23", 23m);
    public static readonly VatRate Rate8 = new("8", 8m);
    public static readonly VatRate Rate5 = new("5", 5m);
    public static readonly VatRate Rate0 = new("0", 0m);

    /// <summary>"zw": exempt from VAT. The invoice must state the legal basis of the exemption.</summary>
    public static readonly VatRate Exempt = new("zw", 0m);

    /// <summary>"np": outside the scope of Polish VAT, e.g. some services for foreign businesses.</summary>
    public static readonly VatRate NotSubject = new("np", 0m);

    private static readonly VatRate[] All = [Rate23, Rate8, Rate5, Rate0, Exempt, NotSubject];

    private VatRate(string code, decimal percent)
    {
        Code = code;
        Percent = percent;
    }

    public string Code { get; }

    public decimal Percent { get; }

    /// <summary>Sort order on the invoice summary: the highest rate first.</summary>
    public int Order => Array.IndexOf(All, this);

    public static string AllowedCodes => string.Join(", ", All.Select(r => r.Code));

    public static VatRate? FromCode(string? code) =>
        All.FirstOrDefault(r => string.Equals(r.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Code;
}
