using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Companies;

/// <summary>Returns the company of the logged-in user.</summary>
public sealed class GetMyCompanyHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<CompanyDto>> HandleAsync(CancellationToken cancellationToken)
    {
        var company = await db.Companies
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.OwnerId == currentUser.Id, cancellationToken);

        return company is null ? CompanyErrors.NotSetUp : CompanyDto.From(company);
    }
}
