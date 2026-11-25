using Microsoft.EntityFrameworkCore;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;

namespace QuickKsef.Application.Common;

/// <summary>
/// The database as the use cases see it. Implemented by the EF Core DbContext in Infrastructure.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Company> Companies { get; }

    DbSet<Contractor> Contractors { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
