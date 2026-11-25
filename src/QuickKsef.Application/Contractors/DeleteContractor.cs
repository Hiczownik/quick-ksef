using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

/// <summary>
/// Deletes a contractor. This will stay safe after invoices exist: an invoice keeps its own copy
/// of the buyer's data, because it must show the data that was valid on the day it was issued.
/// </summary>
public sealed class DeleteContractorHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await db.Contractors
            .Where(c => c.Id == id && c.OwnerId == currentUser.Id)
            .ExecuteDeleteAsync(cancellationToken);

        return deleted == 0 ? ContractorErrors.NotFound : Result.Success();
    }
}
