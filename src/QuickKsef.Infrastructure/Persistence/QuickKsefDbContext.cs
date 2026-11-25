using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace QuickKsef.Infrastructure.Persistence;

public class QuickKsefDbContext(DbContextOptions<QuickKsefDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly,
        // so each entity keeps its mapping in its own file.
        builder.ApplyConfigurationsFromAssembly(typeof(QuickKsefDbContext).Assembly);
    }
}
