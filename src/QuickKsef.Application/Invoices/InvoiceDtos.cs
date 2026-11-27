using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

public sealed record InvoiceLineRequest(string? Name, decimal? Quantity, string? Unit, decimal? UnitNetPrice, string? VatRate);

/// <summary>The draft as the user fills it in. Seller data comes from the company profile.</summary>
public sealed record SaveInvoiceRequest(
    Guid? ContractorId,
    DateOnly? SaleDate,
    DateOnly? DueDate,
    PaymentMethod? PaymentMethod,
    string? VatExemptionBasis,
    IReadOnlyList<InvoiceLineRequest>? Lines,
    string? Currency = null);

public sealed record InvoicePartyDto(string Name, string Nip, string Street, string PostalCode, string City, string CountryCode)
{
    public static InvoicePartyDto From(InvoiceParty party) => new(
        party.Name, party.Nip.Value, party.Address.Street, party.Address.PostalCode, party.Address.City, Address.CountryCode);
}

public sealed record InvoiceLineDto(
    int Position, string Name, decimal Quantity, string Unit, decimal UnitNetPrice, string VatRate, decimal NetAmount);

/// <param name="VatPln">The VAT in PLN; null on a foreign-currency draft (the rate is fixed when issuing).</param>
public sealed record VatRateTotalDto(string VatRate, decimal Net, decimal Vat, decimal Gross, decimal? VatPln);

/// <summary>The NBP rate a foreign-currency invoice's VAT was converted with: 1 Currency = Rate PLN.</summary>
public sealed record ExchangeRateDto(string Currency, decimal Rate, string TableNumber, DateOnly EffectiveDate)
{
    public static ExchangeRateDto? From(ExchangeRate? rate) =>
        rate is null ? null : new(rate.Currency, rate.Rate, rate.TableNumber, rate.EffectiveDate);
}

/// <summary>What a correction corrects, and the lines and totals before it (after = the invoice's own lines).</summary>
public sealed record CorrectionDto(
    Guid CorrectedInvoiceId,
    string? CorrectedNumber,
    DateOnly? CorrectedIssueDate,
    string? CorrectedKsefNumber,
    string? Reason,
    IReadOnlyList<InvoiceLineDto> LinesBefore,
    IReadOnlyList<VatRateTotalDto> SummaryBefore,
    IReadOnlyList<VatRateTotalDto> SummaryAfter)
{
    public static CorrectionDto? From(Invoice invoice) => invoice.IsCorrection
        ? new(
            invoice.CorrectedInvoiceId!.Value,
            invoice.CorrectedNumber,
            invoice.CorrectedIssueDate,
            invoice.CorrectedKsefNumber?.Value,
            invoice.CorrectionReason,
            InvoiceDto.LinesOf(invoice.LinesBefore),
            InvoiceDto.TotalsOf(invoice.VatSummaryBefore()),
            InvoiceDto.TotalsOf(invoice.VatSummaryAfter()))
        : null;
}

/// <summary>One correction of an invoice, for the list on the invoice's page.</summary>
public sealed record CorrectionSummaryDto(Guid Id, string? Number, InvoiceStatus Status, DateOnly? IssueDate, decimal GrossTotal);

public sealed record InvoiceDto(
    Guid Id,
    string? Number,
    InvoiceStatus Status,
    DateOnly? IssueDate,
    DateOnly SaleDate,
    DateOnly DueDate,
    PaymentMethod PaymentMethod,
    string Currency,
    InvoicePartyDto Seller,
    string? SellerBankAccount,
    InvoicePartyDto Buyer,
    string? VatExemptionBasis,
    IReadOnlyList<InvoiceLineDto> Lines,
    IReadOnlyList<VatRateTotalDto> VatSummary,
    decimal NetTotal,
    decimal VatTotal,
    decimal GrossTotal,
    KsefInfoDto Ksef,
    DateOnly? PaidOn = null,
    ExchangeRateDto? ExchangeRate = null,
    decimal? VatTotalPln = null,
    InvoiceKind Kind = InvoiceKind.Regular,
    CorrectionDto? Correction = null,
    IReadOnlyList<CorrectionSummaryDto>? Corrections = null)
{
    internal static List<InvoiceLineDto> LinesOf(IEnumerable<InvoiceLine> lines) => lines
        .OrderBy(l => l.Position)
        .Select(l => new InvoiceLineDto(l.Position, l.Name, l.Quantity, l.Unit, l.UnitNetPrice, l.VatRate.Code, l.NetAmount))
        .ToList();

    internal static List<VatRateTotalDto> TotalsOf(IEnumerable<VatRateTotal> totals) => totals
        .Select(t => new VatRateTotalDto(t.VatRate.Code, t.Net, t.Vat, t.Gross, t.VatPln))
        .ToList();

    /// <param name="hasUpo">Whether the UPO is stored; it's in its own table, so the caller looks it up.</param>
    /// <param name="verificationUrl">The KSeF verification link (KOD I), when the invoice is in KSeF.</param>
    /// <param name="corrections">A regular invoice's corrections, looked up by the caller.</param>
    public static InvoiceDto From(
        Invoice invoice,
        bool hasUpo = false,
        Uri? verificationUrl = null,
        IReadOnlyList<CorrectionSummaryDto>? corrections = null) => new(
        invoice.Id,
        invoice.Number,
        invoice.Status,
        invoice.IssueDate,
        invoice.SaleDate,
        invoice.DueDate,
        invoice.PaymentMethod,
        invoice.Currency,
        InvoicePartyDto.From(invoice.Seller),
        invoice.SellerBankAccount?.Value,
        InvoicePartyDto.From(invoice.Buyer),
        invoice.VatExemptionBasis,
        LinesOf(invoice.Lines),
        TotalsOf(invoice.VatSummary()),
        invoice.NetTotal,
        invoice.VatTotal,
        invoice.GrossTotal,
        new KsefInfoDto(
            invoice.KsefStatus, invoice.KsefNumber?.Value, invoice.KsefAcceptedAt, invoice.KsefError, hasUpo, verificationUrl),
        invoice.PaidOn,
        ExchangeRateDto.From(invoice.ExchangeRate),
        invoice.VatTotalPln,
        invoice.Kind,
        CorrectionDto.From(invoice),
        corrections ?? []);
}

/// <summary>The invoice's way into KSeF, for the invoice page.</summary>
public sealed record KsefInfoDto(
    KsefStatus Status,
    string? KsefNumber,
    DateTimeOffset? AcceptedAt,
    string? Error,
    bool HasUpo,
    /// <summary>
    /// The link in the invoice's QR verification code (KOD I): anyone can check the invoice in KSeF with it.
    /// Set once the invoice file has been sent and KSeF hasn't rejected it.
    /// </summary>
    Uri? VerificationUrl = null);

/// <summary>One row of the invoice list.</summary>
public sealed record InvoiceSummaryDto(
    Guid Id,
    string? Number,
    InvoiceStatus Status,
    DateOnly? IssueDate,
    DateOnly SaleDate,
    DateOnly DueDate,
    string BuyerName,
    string BuyerNip,
    decimal GrossTotal,
    string Currency,
    KsefStatus KsefStatus,
    DateOnly? PaidOn,
    InvoiceKind Kind = InvoiceKind.Regular);
