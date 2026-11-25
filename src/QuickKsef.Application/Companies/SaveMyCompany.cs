using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;

namespace QuickKsef.Application.Companies;

public sealed record SaveMyCompanyCommand(
    string? Name,
    string? Nip,
    string? Street,
    string? PostalCode,
    string? City,
    string? BankAccount);

/// <summary>
/// Creates the logged-in user's company on the first call and updates it afterwards.
/// </summary>
public sealed class SaveMyCompanyHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<CompanyDto>> HandleAsync(SaveMyCompanyCommand command, CancellationToken cancellationToken)
    {
        var details = CompanyDetails.Create(
            command.Name, command.Nip, command.Street, command.PostalCode, command.City, command.BankAccount);

        if (!details.IsSuccess)
        {
            return details.Error!;
        }

        var company = await db.Companies.SingleOrDefaultAsync(c => c.OwnerId == currentUser.Id, cancellationToken);
        if (company is null)
        {
            company = Company.Create(currentUser.Id, details.Value);
            db.Companies.Add(company);
        }
        else
        {
            // Later: block changing the NIP once invoices have been issued.
            company.Update(details.Value);
        }

        await db.SaveChangesAsync(cancellationToken);
        return CompanyDto.From(company);
    }
}
