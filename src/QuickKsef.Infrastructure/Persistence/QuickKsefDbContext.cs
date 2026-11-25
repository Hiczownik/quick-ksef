using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;

namespace QuickKsef.Infrastructure.Persistence;

public class QuickKsefDbContext(DbContextOptions<QuickKsefDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IApplicationDbContext
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<Contractor> Contractors => Set<Contractor>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity keeps its mapping in its own file.
        builder.ApplyConfigurationsFromAssembly(typeof(QuickKsefDbContext).Assembly);
    }
}
