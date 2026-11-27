using System.Globalization;
using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

public enum InvoiceStatus
{
    /// <summary>Editable, no number yet.</summary>
    Draft,

    /// <summary>Has a number and can never change again. Mistakes are fixed with a correction invoice.</summary>
    Issued,
}

/// <summary>Totals of all lines with one VAT rate, as printed in the invoice summary.</summary>
/// <param name="VatPln">
/// The VAT in PLN, which the law requires on a foreign-currency invoice (art. 106e ust. 11). Equal to
/// <paramref name="Vat"/> for a PLN invoice; null on a foreign-currency draft, whose rate isn't known yet.
/// </param>
public sealed record VatRateTotal(VatRate VatRate, decimal Net, decimal Vat, decimal Gross, decimal? VatPln = null);

/// <summary>A sales invoice. Amounts are in <see cref="Currency"/>; PLN equivalents are kept for reporting.</summary>
public sealed partial class Invoice
{
    public const string DefaultCurrency = Currencies.Pln;

    private readonly List<InvoiceLine> _lines = [];

    // For EF Core.
    private Invoice()
    {
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>"FV/2026/11/001". Null while the invoice is a draft.</summary>
    public string? Number { get; private set; }

    /// <summary>Position in the month's numbering; the source of <see cref="Number"/>.</summary>
    public int? SequenceNumber { get; private set; }

    /// <summary>The day the invoice was issued. Null while it's a draft.</summary>
    public DateOnly? IssueDate { get; private set; }

    public DateOnly SaleDate { get; private set; }

    public DateOnly DueDate { get; private set; }

    public PaymentMethod PaymentMethod { get; private set; }

    public string Currency { get; private set; } = DefaultCurrency;

    public bool IsInForeignCurrency => Currency != Currencies.Pln;

    /// <summary>
    /// The NBP rate the VAT was converted to PLN with, fixed when a foreign-currency invoice is issued.
    /// Null for PLN invoices and drafts.
    /// </summary>
    public ExchangeRate? ExchangeRate { get; private set; }

    // PLN equivalents of the totals, for the dashboard and reports. The same as the totals for a PLN invoice;
    // null for a foreign-currency draft.
    public decimal? NetTotalPln { get; private set; }

    public decimal? VatTotalPln { get; private set; }

    public decimal? GrossTotalPln { get; private set; }

    public InvoiceParty Seller { get; private set; } = null!;

    public BankAccountNumber? SellerBankAccount { get; private set; }

    public InvoiceParty Buyer { get; private set; } = null!;

    public string? VatExemptionBasis { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines;

    // Stored, not only calculated, so lists and the dashboard can sum them in SQL.
    public decimal NetTotal { get; private set; }

    public decimal VatTotal { get; private set; }

    public decimal GrossTotal { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public KsefStatus KsefStatus { get; private set; } = KsefStatus.NotSent;

    /// <summary>Where KSeF can be asked about this invoice: the session and the invoice reference numbers.</summary>
    public string? KsefSessionReference { get; private set; }

    public string? KsefInvoiceReference { get; private set; }

    public KsefNumber? KsefNumber { get; private set; }

    public DateTimeOffset? KsefAcceptedAt { get; private set; }

    /// <summary>Why the last attempt failed or KSeF rejected the invoice, for the user to read.</summary>
    public string? KsefError { get; private set; }

    /// <summary>
    /// The day the buyer paid, or null while the invoice is unpaid. Not part of what the invoice says, so unlike
    /// everything else it can change after issuing. "Overdue" isn't stored: it depends on today
    /// (<see cref="IsOverdue"/>).
    /// </summary>
    public DateOnly? PaidOn { get; private set; }

    public static Invoice CreateDraft(Guid ownerId, InvoiceContent content, DateTimeOffset createdAt)
    {
        var invoice = new Invoice
        {
            Id = Guid.CreateVersion7(),
            OwnerId = ownerId,
            Status = InvoiceStatus.Draft,
            CreatedAt = createdAt,
        };
        invoice.Apply(content);
        return invoice;
    }

    /// <summary>Issued, unpaid, and past its due date. Corrections aren't tracked as paid or unpaid.</summary>
    public bool IsOverdue(DateOnly today) => Status == InvoiceStatus.Issued && !IsCorrection && PaidOn is null && DueDate < today;

    /// <param name="paidOn">When the money arrived. May be before the issue date (paid in advance or in cash).</param>
    /// <param name="today">The Polish calendar day: a payment can't be in the future.</param>
    public Result MarkAsPaid(DateOnly paidOn, DateOnly today)
    {
        if (Status != InvoiceStatus.Issued)
        {
            return InvoiceErrors.DraftCannotBePaid;
        }

        if (IsCorrection)
        {
            return InvoiceErrors.CorrectionCannotBePaid;
        }

        if (paidOn > today)
        {
            return InvoiceErrors.PaidInFuture;
        }

        PaidOn = paidOn;
        return Result.Success();
    }

    /// <summary>Undoes <see cref="MarkAsPaid"/>, e.g. after marking the wrong invoice.</summary>
    public Result MarkAsUnpaid()
    {
        if (Status != InvoiceStatus.Issued)
        {
            return InvoiceErrors.DraftCannotBePaid;
        }

        if (IsCorrection)
        {
            return InvoiceErrors.CorrectionCannotBePaid;
        }

        PaidOn = null;
        return Result.Success();
    }

    public Result UpdateDraft(InvoiceContent content)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft;
        }

        if (IsCorrection)
        {
            return InvoiceErrors.CorrectionHasItsOwnForm;
        }

        Apply(content);
        return Result.Success();
    }

    /// <summary>
    /// Gives the invoice its number and freezes it.
    /// </summary>
    /// <param name="today">The issue date (Polish calendar day).</param>
    /// <param name="sequenceNumber">The next free number in <paramref name="today"/>'s month.</param>
    /// <param name="exchangeRate">
    /// Required for a foreign-currency invoice: the NBP rate from the last business day before
    /// <see cref="ExchangeRateDay"/>. Must be null for a PLN invoice.
    /// </param>
    public Result Issue(DateOnly today, int sequenceNumber, ExchangeRate? exchangeRate = null)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft;
        }

        if (IsCorrection && !_correctionChecked)
        {
            throw new InvalidOperationException("A correction is issued with IssueCorrection, which names the corrected invoice.");
        }

        // A correction keeps the corrected invoice's due date, which may well be past.
        if (!IsCorrection && DueDate < today)
        {
            return InvoiceErrors.DueDateInPast;
        }

        var rateFits = IsInForeignCurrency
            ? exchangeRate is not null && exchangeRate.Currency == Currency && exchangeRate.EffectiveDate < ExchangeRateDay(today)
            : exchangeRate is null;
        if (!rateFits)
        {
            // A programming error, not the user's: the handler fetches the rate.
            throw new ArgumentException(
                $"A {Currency} invoice issued on {today} needs the NBP {Currency} rate from before {ExchangeRateDay(today)}.",
                nameof(exchangeRate));
        }

        Status = InvoiceStatus.Issued;
        IssueDate = today;
        SequenceNumber = sequenceNumber;
        Number = FormatNumber(today, sequenceNumber, Kind);
        ExchangeRate = exchangeRate;
        UpdatePlnTotals();
        return Result.Success();
    }

    /// <summary>
    /// The day whose preceding business day's NBP rate converts the VAT (art. 31a of the VAT act): the day the tax
    /// is due, which for an invoice issued on time is the sale (delivery) date; or the issue date, when the invoice
    /// is issued before the sale (art. 31a ust. 2). Special tax points (e.g. prepayments) aren't supported.
    /// </summary>
    public DateOnly ExchangeRateDay(DateOnly issueDate) => SaleDate < issueDate ? SaleDate : issueDate;

    /// <summary>
    /// Queues the invoice for KSeF. Allowed for an issued invoice that isn't in KSeF yet, or whose last
    /// attempt couldn't reach KSeF. A rejected invoice can't be sent again with the same number.
    /// </summary>
    public Result QueueForKsef()
    {
        if (Status != InvoiceStatus.Issued)
        {
            return InvoiceErrors.NotIssued;
        }

        if (KsefStatus is not (KsefStatus.NotSent or KsefStatus.SendFailed))
        {
            return KsefErrors.AlreadySent;
        }

        KsefStatus = KsefStatus.Sending;
        KsefError = null;
        return Result.Success();
    }

    // The transitions below are made by the background jobs. Calling them in the wrong state is a bug,
    // not a user error, so they throw instead of returning a Result.

    public void MarkSentToKsef(string sessionReference, string invoiceReference)
    {
        EnsureKsefStatus(KsefStatus.Sending);
        KsefSessionReference = sessionReference;
        KsefInvoiceReference = invoiceReference;
        KsefStatus = KsefStatus.Sent;
    }

    public void MarkKsefSendFailed(string reason)
    {
        EnsureKsefStatus(KsefStatus.Sending);
        KsefStatus = KsefStatus.SendFailed;
        KsefError = reason;
    }

    public void MarkAcceptedByKsef(KsefNumber number, DateTimeOffset acceptedAt)
    {
        EnsureKsefStatus(KsefStatus.Sent);
        KsefNumber = number;
        KsefAcceptedAt = acceptedAt;
        KsefStatus = KsefStatus.Accepted;
    }

    public void MarkRejectedByKsef(string reason)
    {
        EnsureKsefStatus(KsefStatus.Sent);
        KsefStatus = KsefStatus.Rejected;
        KsefError = reason;
    }

    private void EnsureKsefStatus(KsefStatus expected)
    {
        if (KsefStatus != expected)
        {
            throw new InvalidOperationException($"Invoice {Number} is {KsefStatus} in KSeF, expected {expected}.");
        }
    }

    /// <summary>"FV/2026/11/001" for invoices, "KOR/2026/11/001" for corrections: two series, each without gaps.</summary>
    public static string FormatNumber(DateOnly issueDate, int sequenceNumber, InvoiceKind kind = InvoiceKind.Regular) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{(kind == InvoiceKind.Correction ? "KOR" : "FV")}/{issueDate.Year}/{issueDate.Month:00}/{sequenceNumber:000}");

    /// <summary>
    /// VAT is calculated once per rate from the sum of net amounts, not per line and then added up.
    /// Rounding per line could make the total VAT differ by a few grosze from what the law expects.
    /// For a correction: the difference per rate between its lines after and before.
    /// </summary>
    public IReadOnlyList<VatRateTotal> VatSummary() =>
        (IsCorrection ? Difference(CalculateVatSummary(_linesBefore), CalculateVatSummary(_lines)) : CalculateVatSummary(_lines))
            .ConvertAll(total => total with { VatPln = ToPln(total.Vat) });

    /// <summary>
    /// An amount converted with the invoice's rate, rounded to grosze; the amount itself for a PLN invoice;
    /// null for a foreign-currency draft.
    /// </summary>
    private decimal? ToPln(decimal amount) => IsInForeignCurrency
        ? ExchangeRate is { } rate ? Grosz.Round(amount * rate.Rate) : null
        : amount;

    /// <remarks>
    /// The VAT in PLN is converted per VAT rate and then added up, as on the invoice; the net is converted as a whole.
    /// </remarks>
    private void UpdatePlnTotals()
    {
        var vatPln = VatSummary().Select(t => t.VatPln).ToList();
        NetTotalPln = ToPln(NetTotal);
        VatTotalPln = vatPln.Contains(null) ? null : vatPln.Sum();
        GrossTotalPln = NetTotalPln + VatTotalPln;
    }

    private static List<VatRateTotal> CalculateVatSummary(IEnumerable<InvoiceLine> lines) => lines
        .GroupBy(l => l.VatRate)
        .OrderBy(g => g.Key.Order)
        .Select(g =>
        {
            var net = g.Sum(l => l.NetAmount);
            var vat = Grosz.Round(net * g.Key.Percent / 100m);
            return new VatRateTotal(g.Key, net, vat, net + vat);
        })
        .ToList();

    private void Apply(InvoiceContent content)
    {
        Seller = content.Seller;
        SellerBankAccount = content.SellerBankAccount;
        Buyer = content.Buyer;
        SaleDate = content.SaleDate;
        DueDate = content.DueDate;
        PaymentMethod = content.PaymentMethod;
        VatExemptionBasis = content.VatExemptionBasis;
        Currency = content.Currency;

        _lines.Clear();
        _lines.AddRange(content.Lines);
        RecalculateTotals();
    }

    private void RecalculateTotals()
    {
        var summary = VatSummary();
        NetTotal = summary.Sum(s => s.Net);
        VatTotal = summary.Sum(s => s.Vat);
        GrossTotal = summary.Sum(s => s.Gross);
        UpdatePlnTotals();
    }
}

public static class InvoiceErrors
{
    public static readonly Error NotFound = new("Invoice.NotFound", "Invoice not found.", ErrorType.NotFound);

    public static readonly Error NotDraft = new(
        "Invoice.NotDraft",
        "An issued invoice can't be changed or deleted. Fix mistakes with a correction invoice.",
        ErrorType.Conflict);

    public static readonly Error NotIssued = new(
        "Invoice.NotIssued",
        "The invoice is still a draft. Issue it first: KSeF only accepts invoices with a number and an issue date.",
        ErrorType.Conflict);

    public static readonly Error ChangedByAnotherRequest = new(
        "Invoice.Changed",
        "The invoice was changed in the meantime, e.g. in another tab. Reload it and try again.",
        ErrorType.Conflict);

    public static readonly Error CannotCorrectDraft = new(
        "Invoice.CannotCorrectDraft",
        "A draft can still be edited: change it instead of correcting it.",
        ErrorType.Conflict);

    public static readonly Error CannotCorrectCorrection = new(
        "Invoice.CannotCorrectCorrection",
        "Correct the original invoice: a new correction starts from the latest corrected state.",
        ErrorType.Conflict);

    public static readonly Error CorrectionInForeignCurrency = new(
        "Invoice.CorrectionInForeignCurrency",
        "Corrections of foreign-currency invoices aren't supported yet.",
        ErrorType.Conflict);

    public static readonly Error CorrectionHasItsOwnForm = new(
        "Invoice.CorrectionHasItsOwnForm",
        "This draft is a correction: only its lines and reason can be changed.",
        ErrorType.Conflict);

    public static readonly Error NothingCorrected = new(
        "Invoice.NothingCorrected",
        "The correction doesn't change anything yet. Change the lines before issuing it.",
        ErrorType.Validation,
        new Dictionary<string, string[]> { ["lines"] = ["Change at least one line, or remove one."] });

    public static readonly Error CorrectedInvoiceGoingToKsef = new(
        "Invoice.CorrectedInvoiceGoingToKsef",
        "The corrected invoice is being sent to KSeF. Wait for its KSeF number, then issue the correction.",
        ErrorType.Conflict);

    public static readonly Error CorrectionOutdated = new(
        "Invoice.CorrectionOutdated",
        "Another correction of this invoice was issued after this draft was made. Delete this draft and correct the invoice again.",
        ErrorType.Conflict);

    public static readonly Error CorrectionCannotBePaid = new(
        "Invoice.CorrectionCannotBePaid",
        "Payments are tracked on the invoice, not on its corrections.",
        ErrorType.Conflict);

    public static readonly Error DraftCannotBePaid = new(
        "Invoice.DraftCannotBePaid",
        "A draft isn't an invoice yet, so it can't be paid. Issue it first.",
        ErrorType.Conflict);

    public static readonly Error PaidInFuture = new(
        "Invoice.PaidInFuture",
        "The payment date is in the future.",
        ErrorType.Validation,
        new Dictionary<string, string[]> { ["paidOn"] = ["The payment date can't be in the future."] });

    public static readonly Error PaymentDateMissing = new(
        "Invoice.PaymentDateMissing",
        "Enter the payment date.",
        ErrorType.Validation,
        new Dictionary<string, string[]> { ["paidOn"] = ["Enter the payment date."] });

    public static readonly Error DueDateInPast = new(
        "Invoice.DueDateInPast",
        "The payment due date is before today. Change it before issuing the invoice.",
        ErrorType.Validation,
        new Dictionary<string, string[]> { ["dueDate"] = ["The payment due date can't be before the issue date."] });
}
