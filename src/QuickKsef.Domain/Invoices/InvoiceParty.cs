using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

/// <summary>
/// The seller or the buyer as printed on the invoice: a copy of the data, not a link.
/// An invoice must keep showing the data valid when it was issued, even if the company
/// or the contractor changes or is deleted later.
/// </summary>
public sealed record InvoiceParty
{
    // For EF Core.
    private InvoiceParty()
    {
        Name = null!;
        Nip = null!;
        Address = null!;
    }

    public InvoiceParty(string name, Nip nip, Address address)
    {
        Name = name;
        Nip = nip;
        Address = address;
    }

    public string Name { get; private init; }

    public Nip Nip { get; private init; }

    public Address Address { get; private init; }
}
