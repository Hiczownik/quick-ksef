using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Contractors;

namespace QuickKsef.Application.Contractors;

/// <summary>Adds a contractor to the logged-in user's list.</summary>
public sealed class CreateContractorHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<ContractorDto>> HandleAsync(SaveContractorRequest request, CancellationToken cancellationToken)
    {
        var details = request.ToDetails();
        if (!details.IsSuccess)
        {
            return details.Error!;
        }

        var nip = details.Value.Nip;
        if (await db.Contractors.AnyAsync(c => c.OwnerId == currentUser.Id && c.Nip == nip, cancellationToken))
        {
            return ContractorErrors.DuplicateNip;
        }

        var contractor = Contractor.Create(currentUser.Id, details.Value);
        db.Contractors.Add(contractor);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // The same NIP was added by a parallel request after the check above.
            return ContractorErrors.DuplicateNip;
        }

        return ContractorDto.From(contractor);
    }
}
