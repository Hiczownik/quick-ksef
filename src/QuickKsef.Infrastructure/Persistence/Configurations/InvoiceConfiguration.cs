using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Persistence.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    private const string MoneyType = "decimal(18,2)";

    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");

        builder.HasKey(i => i.Id);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(i => i.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        // Optimistic concurrency: an update fails if the row changed since it was read,
        // e.g. the same draft being issued twice at the same moment.
        // PostgreSQL's system column xmin, which changes on every update (Npgsql maps a uint row version to it).
        builder.Property<uint>("RowVersion").IsRowVersion();

        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(i => i.PaymentMethod).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(i => i.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false);

        // The last line of defence against duplicate numbers. Drafts have no number yet.
        builder.Property(i => i.Number).HasMaxLength(30).IsUnicode(false);
        builder.HasIndex(i => new { i.OwnerId, i.Number }).IsUnique().HasFilter("\"Number\" IS NOT NULL");

        // For the list: filter by status and issue date.
        builder.HasIndex(i => new { i.OwnerId, i.Status, i.IssueDate });

        builder.Property(i => i.NetTotal).HasColumnType(MoneyType);
        builder.Property(i => i.VatTotal).HasColumnType(MoneyType);
        builder.Property(i => i.GrossTotal).HasColumnType(MoneyType);
        builder.Property(i => i.NetTotalPln).HasColumnType(MoneyType);
        builder.Property(i => i.VatTotalPln).HasColumnType(MoneyType);
        builder.Property(i => i.GrossTotalPln).HasColumnType(MoneyType);

        // In the invoice's own row: one rate per invoice, and the invoice is never shown without it.
        builder.OwnsOne(i => i.ExchangeRate, rate =>
        {
            rate.Property(r => r.Currency).HasColumnName("ExchangeRateCurrency").HasMaxLength(3).IsFixedLength().IsUnicode(false);
            // NBP publishes 4 decimal places (6 for some currencies in other tables).
            rate.Property(r => r.Rate).HasColumnName("ExchangeRate").HasPrecision(18, 6);
            rate.Property(r => r.TableNumber).HasColumnName("ExchangeRateTable").HasMaxLength(30).IsUnicode(false);
            rate.Property(r => r.EffectiveDate).HasColumnName("ExchangeRateDate");
        });

        builder.Property(i => i.VatExemptionBasis).HasMaxLength(InvoiceContent.ExemptionBasisMaxLength);

        builder.Property(i => i.SellerBankAccount)
            .HasConversion(account => account!.Value, value => BankAccountNumber.Create(value).Value)
            .HasMaxLength(26).IsFixedLength().IsUnicode(false);

        builder.Property(i => i.KsefStatus).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(i => i.KsefSessionReference).HasMaxLength(64).IsUnicode(false);
        builder.Property(i => i.KsefInvoiceReference).HasMaxLength(64).IsUnicode(false);
        builder.Property(i => i.KsefNumber)
            .HasConversion(number => number!.Value, value => KsefNumber.Create(value).Value)
            .HasMaxLength(KsefNumber.Length).IsFixedLength().IsUnicode(false);
        builder.Property(i => i.KsefError).HasMaxLength(2000);

        builder.ComplexProperty(i => i.Seller, party => ConfigureParty(party, "Seller"));
        builder.ComplexProperty(i => i.Buyer, party => ConfigureParty(party, "Buyer"));

        builder.OwnsMany(i => i.Lines, line => ConfigureLine(line, "InvoiceLines"));
        builder.Navigation(i => i.Lines).HasField("_lines");

        // Corrections: the lines as they were before, in their own table; the corrected invoice by id, kept as long
        // as its corrections exist (issued invoices are never deleted anyway).
        builder.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(i => i.CorrectionReason).HasMaxLength(Invoice.CorrectionReasonMaxLength);
        builder.Property(i => i.CorrectedNumber).HasMaxLength(30).IsUnicode(false);
        builder.Property(i => i.CorrectedKsefNumber)
            .HasConversion(number => number!.Value, value => KsefNumber.Create(value).Value)
            .HasMaxLength(KsefNumber.Length).IsFixedLength().IsUnicode(false);
        builder.HasOne<Invoice>()
            .WithMany()
            .HasForeignKey(i => i.CorrectedInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.OwnsMany(i => i.LinesBefore, line => ConfigureLine(line, "InvoiceLinesBefore"));
        builder.Navigation(i => i.LinesBefore).HasField("_linesBefore");
    }

    private static void ConfigureLine(OwnedNavigationBuilder<Invoice, InvoiceLine> line, string table)
    {
        line.ToTable(table);
        line.WithOwner().HasForeignKey("InvoiceId");

        // Lines are replaced as a whole when a draft is saved, so they get a database-generated key
        // instead of (InvoiceId, Position), which would clash between the old and the new lines.
        line.Property<int>("Id");
        line.HasKey("Id");

        line.Property(l => l.Name).HasMaxLength(InvoiceLine.NameMaxLength);
        line.Property(l => l.Unit).HasMaxLength(InvoiceLine.UnitMaxLength);
        line.Property(l => l.Quantity).HasColumnType("decimal(18,6)");
        line.Property(l => l.UnitNetPrice).HasColumnType(MoneyType);
        line.Property(l => l.NetAmount).HasColumnType(MoneyType);
        line.Property(l => l.VatRate)
            .HasConversion(rate => rate.Code, code => VatRate.FromCode(code)!)
            .HasMaxLength(2).IsUnicode(false);
    }

    private static void ConfigureParty(ComplexPropertyBuilder<InvoiceParty> party, string prefix)
    {
        party.Property(p => p.Name).HasColumnName(prefix + "Name").HasMaxLength(256);
        party.Property(p => p.Nip)
            .HasColumnName(prefix + "Nip")
            .HasConversion(nip => nip.Value, value => Nip.Create(value).Value)
            .HasMaxLength(10).IsFixedLength().IsUnicode(false);

        party.ComplexProperty(p => p.Address, address =>
        {
            address.Property(a => a.Street).HasColumnName(prefix + "Street").HasMaxLength(Address.StreetMaxLength);
            address.Property(a => a.PostalCode).HasColumnName(prefix + "PostalCode")
                .HasMaxLength(6).IsFixedLength().IsUnicode(false);
            address.Property(a => a.City).HasColumnName(prefix + "City").HasMaxLength(Address.CityMaxLength);
        });
    }
}
