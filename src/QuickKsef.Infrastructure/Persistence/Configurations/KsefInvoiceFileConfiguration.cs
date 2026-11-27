using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Persistence.Configurations;

internal sealed class KsefInvoiceFileConfiguration : IEntityTypeConfiguration<KsefInvoiceFile>
{
    private const int Sha256Length = 32;

    public void Configure(EntityTypeBuilder<KsefInvoiceFile> builder)
    {
        builder.ToTable("KsefInvoiceFiles");

        // One sent file per invoice (an invoice reaches KSeF once); deleted with its invoice.
        builder.HasKey(f => f.InvoiceId);
        builder.HasOne<Invoice>()
            .WithOne()
            .HasForeignKey<KsefInvoiceFile>(f => f.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(f => f.Content).HasColumnType("varbinary(max)");
        builder.Property(f => f.Sha256).HasMaxLength(Sha256Length).IsFixedLength();
    }
}
