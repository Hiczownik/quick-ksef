using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

public sealed class GetContractorHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<ContractorDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var contractor = await db.Contractors
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == id && c.OwnerId == currentUser.Id, cancellationToken);

        return contractor is null ? ContractorErrors.NotFound : ContractorDto.From(contractor);
    }
}
