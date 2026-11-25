using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

public sealed class UpdateContractorHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<ContractorDto>> HandleAsync(
        Guid id, SaveContractorRequest request, CancellationToken cancellationToken)
    {
        var contractor = await db.Contractors
            .SingleOrDefaultAsync(c => c.Id == id && c.OwnerId == currentUser.Id, cancellationToken);
        if (contractor is null)
        {
            return ContractorErrors.NotFound;
        }

        var details = request.ToDetails();
        if (!details.IsSuccess)
        {
            return details.Error!;
        }

        var nip = details.Value.Nip;
        var nipTaken = await db.Contractors
            .AnyAsync(c => c.OwnerId == currentUser.Id && c.Nip == nip && c.Id != id, cancellationToken);
        if (nipTaken)
        {
            return ContractorErrors.DuplicateNip;
        }

        contractor.Update(details.Value);
        await db.SaveChangesAsync(cancellationToken);

        return ContractorDto.From(contractor);
    }
}
