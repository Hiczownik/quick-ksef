using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Common;

/// <summary>
/// The database as the use cases see it. Implemented by the EF Core DbContext in Infrastructure.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Company> Companies { get; }

    DbSet<Contractor> Contractors { get; }

    DbSet<Invoice> Invoices { get; }

    DbSet<KsefUpo> KsefUpos { get; }

    DbSet<KsefInvoiceFile> KsefInvoiceFiles { get; }

    /// <summary>Used to start a retry from a clean state after a concurrency conflict.</summary>
    ChangeTracker ChangeTracker { get; }

    /// <exception cref="UniqueConstraintViolationException">A unique index was violated.</exception>
    /// <exception cref="DbUpdateConcurrencyException">The row was changed by someone else in the meantime.</exception>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
