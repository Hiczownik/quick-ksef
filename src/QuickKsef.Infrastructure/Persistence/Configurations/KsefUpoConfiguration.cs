using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Persistence.Configurations;

internal sealed class KsefUpoConfiguration : IEntityTypeConfiguration<KsefUpo>
{
    public void Configure(EntityTypeBuilder<KsefUpo> builder)
    {
        builder.ToTable("KsefUpos");

        // One UPO per invoice; deleted with its invoice (only drafts can be deleted, and they have none).
        builder.HasKey(u => u.InvoiceId);
        builder.HasOne<Invoice>()
            .WithOne()
            .HasForeignKey<KsefUpo>(u => u.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(u => u.Content).HasColumnType("varbinary(max)");
    }
}
