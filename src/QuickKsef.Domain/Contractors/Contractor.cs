using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Contractors;

/// <summary>
/// A business the user sells to: the buyer on their invoices.
/// Polish VAT payers only for now, so every contractor has a NIP.
/// </summary>
public sealed class Contractor
{
    // For EF Core.
    private Contractor()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The user whose contractor list this belongs to.</summary>
    public Guid OwnerId { get; private set; }

    public string Name { get; private set; } = null!;

    public Nip Nip { get; private set; } = null!;

    public Address Address { get; private set; } = null!;

    public static Contractor Create(Guid ownerId, ContractorDetails details)
    {
        var contractor = new Contractor { Id = Guid.CreateVersion7(), OwnerId = ownerId };
        contractor.Update(details);
        return contractor;
    }

    public void Update(ContractorDetails details)
    {
        Name = details.Name;
        Nip = details.Nip;
        Address = details.Address;
    }
}
