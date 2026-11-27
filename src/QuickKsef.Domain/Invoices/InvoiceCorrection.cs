using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

public enum InvoiceKind
{
    /// <summary>A sales invoice (FA(3) "VAT").</summary>
    Regular,

    /// <summary>A correction of an issued invoice (FA(3) "KOR"), numbered in its own series.</summary>
    Correction,
}

/// <summary>
/// Correction invoices (faktura korygująca, art. 106j of the VAT act). A correction lists the lines as they were
/// (<see cref="LinesBefore"/>) and as they are now (<see cref="Lines"/>); its totals and VAT are the differences,
/// negative when the price goes down. Later corrections of the same invoice start from the previous correction's lines.
/// </summary>
/// <remarks>
/// Only the lines can be corrected; the parties and dates are copied from the invoice. Corrections of foreign-currency
/// invoices aren't supported (the rate rules for them differ), and corrections aren't paid or tracked as unpaid.
/// </remarks>
public sealed partial class Invoice
{
    public const int CorrectionReasonMaxLength = 256;

    private readonly List<InvoiceLine> _linesBefore = [];

    public InvoiceKind Kind { get; private set; } = InvoiceKind.Regular;

    public bool IsCorrection => Kind == InvoiceKind.Correction;

    /// <summary>The invoice this one corrects. Null for a regular invoice.</summary>
    public Guid? CorrectedInvoiceId { get; private set; }

    /// <summary>Why the invoice is corrected (PrzyczynaKorekty). Optional by law, but it helps the buyer.</summary>
    public string? CorrectionReason { get; private set; }

    // How the correction refers to the invoice it corrects (DaneFaKorygowanej). The number and date never change;
    // the KSeF number is fixed when the correction is issued, as the invoice may reach KSeF in the meantime.
    public string? CorrectedNumber { get; private set; }

    public DateOnly? CorrectedIssueDate { get; private set; }

    /// <summary>The corrected invoice's KSeF number; null when it was issued outside KSeF (or not yet issued).</summary>
    public KsefNumber? CorrectedKsefNumber { get; private set; }

    /// <summary>Set by <see cref="IssueCorrection"/>, the only way to issue a correction.</summary>
    private bool _correctionChecked;

    /// <summary>A correction's lines as they were before it. Empty for a regular invoice.</summary>
    public IReadOnlyList<InvoiceLine> LinesBefore => _linesBefore;

    /// <summary>
    /// A draft correcting <paramref name="original"/>, starting with no change: the lines after equal the lines before.
    /// </summary>
    /// <param name="currentLines">
    /// The invoice's lines as they are now: the original's, or the after-lines of its latest issued correction.
    /// </param>
    public static Result<Invoice> CreateCorrectionDraft(
        Invoice original, IReadOnlyList<InvoiceLine> currentLines, DateTimeOffset createdAt)
    {
        if (original.Status != InvoiceStatus.Issued)
        {
            return InvoiceErrors.CannotCorrectDraft;
        }

        if (original.IsCorrection)
        {
            return InvoiceErrors.CannotCorrectCorrection;
        }

        if (original.IsInForeignCurrency)
        {
            return InvoiceErrors.CorrectionInForeignCurrency;
        }

        var correction = new Invoice
        {
            Id = Guid.CreateVersion7(),
            OwnerId = original.OwnerId,
            Status = InvoiceStatus.Draft,
            Kind = InvoiceKind.Correction,
            CreatedAt = createdAt,
            CorrectedInvoiceId = original.Id,
            CorrectedNumber = original.Number,
            CorrectedIssueDate = original.IssueDate,
            Seller = original.Seller,
            SellerBankAccount = original.SellerBankAccount,
            Buyer = original.Buyer,
            SaleDate = original.SaleDate,
            DueDate = original.DueDate,
            PaymentMethod = original.PaymentMethod,
            Currency = original.Currency,
            VatExemptionBasis = original.VatExemptionBasis,
        };
        correction._linesBefore.AddRange(currentLines.OrderBy(l => l.Position).Select((l, i) => l.CopyAt(i + 1)));
        correction._lines.AddRange(correction._linesBefore.Select(l => l.CopyAt(l.Position)));
        correction.RecalculateTotals();
        return correction;
    }

    /// <summary>Sets the lines after the correction. No lines at all cancels the invoice (a correction to zero).</summary>
    public Result UpdateCorrectionDraft(string? reason, IReadOnlyList<InvoiceLineInput>? lines, string? vatExemptionBasis)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft;
        }

        if (!IsCorrection)
        {
            throw new InvalidOperationException("Only a correction has a reason and lines before.");
        }

        var errors = new ValidationErrors();
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason?.Length > CorrectionReasonMaxLength)
        {
            errors.Add("correctionReason", $"The reason can have at most {CorrectionReasonMaxLength} characters.");
        }

        lines ??= [];
        var validLines = new List<InvoiceLine>();
        if (lines.Count > InvoiceContent.MaxLines)
        {
            errors.Add("lines", $"An invoice can have at most {InvoiceContent.MaxLines} lines.");
        }
        else
        {
            validLines.AddRange(lines.Select((line, i) => InvoiceLine.Create(i + 1, line, errors)).OfType<InvoiceLine>());
        }

        vatExemptionBasis = string.IsNullOrWhiteSpace(vatExemptionBasis) ? null : vatExemptionBasis.Trim();
        var hasExemptLines = validLines.Concat(_linesBefore).Any(l => l.VatRate == VatRate.Exempt);
        if (vatExemptionBasis?.Length > InvoiceContent.ExemptionBasisMaxLength)
        {
            errors.Add("vatExemptionBasis", $"Exemption basis can have at most {InvoiceContent.ExemptionBasisMaxLength} characters.");
        }
        else if (vatExemptionBasis is null && hasExemptLines)
        {
            errors.Add("vatExemptionBasis", "Give the legal basis of the VAT exemption for the \"zw\" lines.");
        }

        if (errors.Any)
        {
            return errors.ToError("Invoice.Invalid", "The correction data is invalid.");
        }

        CorrectionReason = reason;
        VatExemptionBasis = vatExemptionBasis;
        _lines.Clear();
        _lines.AddRange(validLines);
        RecalculateTotals();
        return Result.Success();
    }

    /// <summary>
    /// Whether this correction still starts from the invoice as it is: another correction of the same invoice may have
    /// been issued since this draft was made, and then its lines before are out of date.
    /// </summary>
    public bool StartsFrom(IReadOnlyList<InvoiceLine> currentLines) =>
        currentLines.Count == _linesBefore.Count
        && currentLines.OrderBy(l => l.Position).Zip(_linesBefore.OrderBy(l => l.Position)).All(pair => pair.First.SameAs(pair.Second));

    /// <summary>Whether the lines after differ from the lines before: a correction that changes nothing is pointless.</summary>
    public bool ChangesAnything =>
        _lines.Count != _linesBefore.Count
        || _lines.OrderBy(l => l.Position).Zip(_linesBefore.OrderBy(l => l.Position)).Any(pair => !pair.First.SameAs(pair.Second));

    /// <summary>Gives the correction its number (KOR/…) and fixes how it refers to the corrected invoice.</summary>
    /// <param name="original">The corrected invoice, as it is now (its KSeF number may have arrived meanwhile).</param>
    public Result IssueCorrection(DateOnly today, int sequenceNumber, Invoice original)
    {
        if (!IsCorrection || original.Id != CorrectedInvoiceId)
        {
            throw new ArgumentException("A correction is issued with the invoice it corrects.", nameof(original));
        }

        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft;
        }

        if (!ChangesAnything)
        {
            return InvoiceErrors.NothingCorrected;
        }

        // While the invoice is on its way into KSeF its KSeF number isn't known yet, and the correction must name it.
        if (original.KsefStatus is KsefStatus.Sending or KsefStatus.Sent)
        {
            return InvoiceErrors.CorrectedInvoiceGoingToKsef;
        }

        CorrectedKsefNumber = original.KsefStatus == KsefStatus.Accepted ? original.KsefNumber : null;
        _correctionChecked = true;
        return Issue(today, sequenceNumber);
    }

    /// <summary>The correction's lines before and after, each summed per VAT rate.</summary>
    public IReadOnlyList<VatRateTotal> VatSummaryBefore() => CalculateVatSummary(_linesBefore);

    public IReadOnlyList<VatRateTotal> VatSummaryAfter() => CalculateVatSummary(_lines);

    /// <summary>After minus before, per VAT rate: what a correction's summary (P_13, P_14) shows.</summary>
    private static List<VatRateTotal> Difference(IReadOnlyList<VatRateTotal> before, IReadOnlyList<VatRateTotal> after) =>
        before.Select(t => t.VatRate).Union(after.Select(t => t.VatRate))
            .OrderBy(rate => rate.Order)
            .Select(rate =>
            {
                var was = before.SingleOrDefault(t => t.VatRate == rate);
                var now = after.SingleOrDefault(t => t.VatRate == rate);
                return new VatRateTotal(
                    rate,
                    (now?.Net ?? 0m) - (was?.Net ?? 0m),
                    (now?.Vat ?? 0m) - (was?.Vat ?? 0m),
                    (now?.Gross ?? 0m) - (was?.Gross ?? 0m));
            })
            .ToList();
}
