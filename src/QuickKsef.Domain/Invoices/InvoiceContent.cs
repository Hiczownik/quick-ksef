using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

public enum PaymentMethod
{
    Transfer,
    Cash,
}

/// <summary>Everything the user can edit on a draft, validated as a whole.</summary>
public sealed class InvoiceContent
{
    public const int MaxLines = 100;
    public const int ExemptionBasisMaxLength = 256;

    private InvoiceContent(
        InvoiceParty seller,
        BankAccountNumber? sellerBankAccount,
        InvoiceParty buyer,
        DateOnly saleDate,
        DateOnly dueDate,
        PaymentMethod paymentMethod,
        string? vatExemptionBasis,
        IReadOnlyList<InvoiceLine> lines,
        string currency)
    {
        Currency = currency;
        Seller = seller;
        SellerBankAccount = sellerBankAccount;
        Buyer = buyer;
        SaleDate = saleDate;
        DueDate = dueDate;
        PaymentMethod = paymentMethod;
        VatExemptionBasis = vatExemptionBasis;
        Lines = lines;
    }

    public InvoiceParty Seller { get; }

    public BankAccountNumber? SellerBankAccount { get; }

    public InvoiceParty Buyer { get; }

    /// <summary>When the goods were delivered or the service was done. Decides the tax period.</summary>
    public DateOnly SaleDate { get; }

    public DateOnly DueDate { get; }

    public PaymentMethod PaymentMethod { get; }

    /// <summary>Legal basis of a VAT exemption, e.g. "art. 113 ust. 1 ustawy o VAT". Required for "zw" lines.</summary>
    public string? VatExemptionBasis { get; }

    public IReadOnlyList<InvoiceLine> Lines { get; }

    /// <summary>The currency of every amount on the invoice: PLN, or one with an NBP rate (<see cref="Currencies"/>).</summary>
    public string Currency { get; }

    /// <param name="errors">
    /// Errors found before the domain was called (e.g. an unknown contractor), so the user gets all of them at once.
    /// </param>
    /// <param name="currency">Null means PLN.</param>
    public static Result<InvoiceContent> Create(
        InvoiceParty seller,
        BankAccountNumber? sellerBankAccount,
        InvoiceParty? buyer,
        DateOnly? saleDate,
        DateOnly? dueDate,
        PaymentMethod? paymentMethod,
        string? vatExemptionBasis,
        IReadOnlyList<InvoiceLineInput>? lines,
        ValidationErrors errors,
        string? currency = null)
    {
        currency = string.IsNullOrWhiteSpace(currency) ? Currencies.Pln : currency.Trim().ToUpperInvariant();
        if (!Currencies.IsSupported(currency))
        {
            errors.Add("currency", "Choose PLN or a currency with an NBP exchange rate (table A).");
        }

        if (buyer is null && !errors.Contains("contractorId"))
        {
            errors.Add("contractorId", "Choose a contractor.");
        }

        if (saleDate is null)
        {
            errors.Add("saleDate", "Sale date is required.");
        }

        // A due date before the sale date is fine (prepayment); only a due date before the issue date
        // is checked, when the invoice is issued.
        if (dueDate is null)
        {
            errors.Add("dueDate", "Payment due date is required.");
        }

        if (paymentMethod is null)
        {
            errors.Add("paymentMethod", "Payment method is required.");
        }
        else if (paymentMethod == PaymentMethod.Transfer && sellerBankAccount is null)
        {
            errors.Add("paymentMethod", "Add a bank account to your company profile to get paid by transfer.");
        }

        var validLines = new List<InvoiceLine>();
        if (lines is null || lines.Count == 0)
        {
            errors.Add("lines", "An invoice needs at least one line.");
        }
        else if (lines.Count > MaxLines)
        {
            errors.Add("lines", $"An invoice can have at most {MaxLines} lines.");
        }
        else
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (InvoiceLine.Create(i + 1, lines[i], errors) is { } line)
                {
                    validLines.Add(line);
                }
            }
        }

        vatExemptionBasis = string.IsNullOrWhiteSpace(vatExemptionBasis) ? null : vatExemptionBasis.Trim();
        if (vatExemptionBasis?.Length > ExemptionBasisMaxLength)
        {
            errors.Add("vatExemptionBasis", $"Exemption basis can have at most {ExemptionBasisMaxLength} characters.");
        }
        else if (vatExemptionBasis is null && validLines.Any(l => l.VatRate == VatRate.Exempt))
        {
            errors.Add("vatExemptionBasis", "Give the legal basis of the VAT exemption for the \"zw\" lines.");
        }

        if (errors.Any)
        {
            return errors.ToError("Invoice.Invalid", "The invoice data is invalid.");
        }

        return new InvoiceContent(
            seller, sellerBankAccount, buyer!, saleDate!.Value, dueDate!.Value, paymentMethod!.Value, vatExemptionBasis, validLines, currency);
    }
}
