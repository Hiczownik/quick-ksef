using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Persistence;

public class QuickKsefDbContext(DbContextOptions<QuickKsefDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IApplicationDbContext, IDataProtectionKeyContext
{
    // SQL Server error numbers for "duplicate key in a unique index / unique constraint".
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Contractor> Contractors => Set<Contractor>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<KsefUpo> KsefUpos => Set<KsefUpo>();

    public DbSet<KsefInvoiceFile> KsefInvoiceFiles => Set<KsefInvoiceFile>();

    /// <summary>Data Protection keys (used to encrypt KSeF tokens), so they survive restarts and deployments.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            throw new UniqueConstraintViolationException("A unique index was violated.", exception);
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity keeps its mapping in its own file.
        builder.ApplyConfigurationsFromAssembly(typeof(QuickKsefDbContext).Assembly);
    }
}
