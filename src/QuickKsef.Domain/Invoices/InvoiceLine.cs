using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

/// <summary>A line as the user typed it, before validation.</summary>
public sealed record InvoiceLineInput(string? Name, decimal? Quantity, string? Unit, decimal? UnitNetPrice, string? VatRate);

/// <summary>One product or service on an invoice. Prices are net; VAT is calculated per rate for the whole invoice.</summary>
public sealed class InvoiceLine
{
    public const int NameMaxLength = 256;
    public const int UnitMaxLength = 20;
    public const int QuantityDecimals = 6;
    public const decimal MaxAmount = 1_000_000_000m;

    // For EF Core.
    private InvoiceLine()
    {
    }

    public int Position { get; private set; }

    public string Name { get; private set; } = null!;

    public decimal Quantity { get; private set; }

    /// <summary>Unit of measure, e.g. "szt.", "h", "usł.".</summary>
    public string Unit { get; private set; } = null!;

    public decimal UnitNetPrice { get; private set; }

    public VatRate VatRate { get; private set; } = null!;

    /// <summary>Quantity × unit price, rounded to grosze.</summary>
    public decimal NetAmount { get; private set; }

    /// <summary>Validates one line. Errors are keyed like "lines[2].quantity" so the form can mark the exact field.</summary>
    internal static InvoiceLine? Create(int position, InvoiceLineInput input, ValidationErrors errors)
    {
        var prefix = $"lines[{position - 1}].";
        var errorCount = errors.Count;

        var name = input.Name?.Trim();
        errors.Require(prefix + "name", name, "Name", NameMaxLength);

        var unit = input.Unit?.Trim();
        errors.Require(prefix + "unit", unit, "Unit", UnitMaxLength);

        if (input.Quantity is not { } quantity)
        {
            errors.Add(prefix + "quantity", "Quantity is required.");
        }
        else if (quantity <= 0 || quantity > MaxAmount)
        {
            errors.Add(prefix + "quantity", "Quantity must be greater than 0.");
        }
        else if (!Grosz.HasAtMostDecimals(quantity, QuantityDecimals))
        {
            errors.Add(prefix + "quantity", $"Quantity can have at most {QuantityDecimals} decimal places.");
        }

        if (input.UnitNetPrice is not { } price)
        {
            errors.Add(prefix + "unitNetPrice", "Unit price is required.");
        }
        else if (price < 0 || price > MaxAmount)
        {
            errors.Add(prefix + "unitNetPrice", "Unit price must be 0 or more.");
        }
        else if (!Grosz.HasAtMostDecimals(price, 2))
        {
            errors.Add(prefix + "unitNetPrice", "Unit price can have at most 2 decimal places.");
        }

        var vatRate = VatRate.FromCode(input.VatRate);
        if (vatRate is null)
        {
            errors.Add(prefix + "vatRate", $"VAT rate must be one of: {VatRate.AllowedCodes}.");
        }

        if (errors.Count > errorCount)
        {
            return null;
        }

        return new InvoiceLine
        {
            Position = position,
            Name = name!,
            Quantity = input.Quantity!.Value,
            Unit = unit!,
            UnitNetPrice = input.UnitNetPrice!.Value,
            VatRate = vatRate!,
            NetAmount = Grosz.Round(input.Quantity.Value * input.UnitNetPrice.Value),
        };
    }

    /// <summary>The same line at another position: a correction copies the lines it corrects.</summary>
    internal InvoiceLine CopyAt(int position) => new()
    {
        Position = position,
        Name = Name,
        Quantity = Quantity,
        Unit = Unit,
        UnitNetPrice = UnitNetPrice,
        VatRate = VatRate,
        NetAmount = NetAmount,
    };

    /// <summary>Same item, quantity, price and rate: what a correction compares to find out whether anything changed.</summary>
    internal bool SameAs(InvoiceLine other) =>
        Name == other.Name && Quantity == other.Quantity && Unit == other.Unit
        && UnitNetPrice == other.UnitNetPrice && VatRate == other.VatRate;
}
