using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

/// <param name="Search">Part of the name, or a full NIP in any common format.</param>
public sealed record ListContractorsQuery(string? Search, int? Page, int? PageSize);

/// <summary>The logged-in user's contractors, sorted by name, one page at a time.</summary>
public sealed class ListContractorsHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<PagedList<ContractorDto>> HandleAsync(ListContractorsQuery query, CancellationToken cancellationToken)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);

        var contractors = db.Contractors.AsNoTracking().Where(c => c.OwnerId == currentUser.Id);

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            // The NIP column goes through a value converter, so it's matched exactly instead of with LIKE.
            var nip = Nip.Create(search);
            var lowered = search.ToLowerInvariant();
            // Inside the query this is SQL lower(), not .NET's culture rules: PostgreSQL compares text
            // case-sensitively, and people type names in any case.
#pragma warning disable CA1304, CA1311, CA1862
            contractors = nip.IsSuccess
                ? contractors.Where(c => c.Nip == nip.Value || c.Name.ToLower().Contains(lowered))
                : contractors.Where(c => c.Name.ToLower().Contains(lowered));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var totalCount = await contractors.CountAsync(cancellationToken);
        var items = await contractors
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedList<ContractorDto>(items.ConvertAll(ContractorDto.From), page, pageSize, totalCount);
    }
}
