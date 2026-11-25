using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Companies;

/// <summary>
/// The user's own business: the seller on every invoice they issue.
/// Each user account has exactly one company.
/// </summary>
public sealed class Company
{
    // For EF Core.
    private Company()
    {
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public string Name { get; private set; } = null!;

    public Nip Nip { get; private set; } = null!;

    public Address Address { get; private set; } = null!;

    /// <summary>Optional: printed on invoices for bank transfer payments.</summary>
    public BankAccountNumber? BankAccount { get; private set; }

    public static Company Create(Guid ownerId, CompanyDetails details)
    {
        var company = new Company { Id = Guid.CreateVersion7(), OwnerId = ownerId };
        company.Update(details);
        return company;
    }

    public void Update(CompanyDetails details)
    {
        Name = details.Name;
        Nip = details.Nip;
        Address = details.Address;
        BankAccount = details.BankAccount;
    }
}
