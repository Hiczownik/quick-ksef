using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Persistence;

public class QuickKsefDbContext(DbContextOptions<QuickKsefDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IApplicationDbContext, IDataProtectionKeyContext
{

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
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new UniqueConstraintViolationException("A unique index was violated.", exception);
        }
    }

    /// <summary>
    /// PostgreSQL keeps instants in UTC (timestamptz), and Npgsql refuses a DateTimeOffset with any other offset.
    /// Times from outside (e.g. KSeF answers with +01:00) are converted to UTC on the way in; the instant is the same.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    private sealed class UtcDateTimeOffsetConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
        value => value.ToUniversalTime(), value => value);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity keeps its mapping in its own file.
        builder.ApplyConfigurationsFromAssembly(typeof(QuickKsefDbContext).Assembly);
    }
}
