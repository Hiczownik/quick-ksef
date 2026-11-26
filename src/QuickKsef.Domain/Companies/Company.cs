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

    /// <summary>
    /// The KSeF token that lets the app send invoices for this company, already encrypted by the caller.
    /// The domain never sees the plain token.
    /// </summary>
    public string? ProtectedKsefToken { get; private set; }

    public DateTimeOffset? KsefConnectedAt { get; private set; }

    public bool IsConnectedToKsef => ProtectedKsefToken is not null;

    public void ConnectToKsef(string protectedToken, DateTimeOffset connectedAt)
    {
        ProtectedKsefToken = protectedToken;
        KsefConnectedAt = connectedAt;
    }

    public void DisconnectFromKsef()
    {
        ProtectedKsefToken = null;
        KsefConnectedAt = null;
    }

    public static Company Create(Guid ownerId, CompanyDetails details)
    {
        var company = new Company { Id = Guid.CreateVersion7(), OwnerId = ownerId };
        company.Update(details);
        return company;
    }

    public void Update(CompanyDetails details)
    {
        // A KSeF token works only for the NIP it was created for.
        if (Nip is not null && Nip != details.Nip)
        {
            DisconnectFromKsef();
        }

        Name = details.Name;
        Nip = details.Nip;
        Address = details.Address;
        BankAccount = details.BankAccount;
    }
}
