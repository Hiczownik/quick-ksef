using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;

namespace QuickKsef.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies");

        builder.HasKey(c => c.Id);

        // One company per user account.
        builder.HasIndex(c => c.OwnerId).IsUnique();
        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<Company>(c => c.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(c => c.Name).HasMaxLength(CompanyDetails.NameMaxLength);

        // Value objects are stored as plain columns. Values in the database were validated
        // when they were saved, so loading them back through Create() always succeeds.
        builder.Property(c => c.Nip)
            .HasConversion(nip => nip.Value, value => Nip.Create(value).Value)
            .HasMaxLength(10).IsFixedLength().IsUnicode(false);

        builder.Property(c => c.BankAccount)
            .HasConversion(account => account!.Value, value => BankAccountNumber.Create(value).Value)
            .HasMaxLength(26).IsFixedLength().IsUnicode(false);

        // Encrypted with Data Protection (ISecretProtector); never stored in plain text.
        builder.Property(c => c.ProtectedKsefToken).HasMaxLength(2000).IsUnicode(false);
        builder.Ignore(c => c.IsConnectedToKsef);

        builder.ComplexProperty(c => c.Address, address =>
        {
            address.Property(a => a.Street).HasColumnName("Street").HasMaxLength(Address.StreetMaxLength);
            address.Property(a => a.PostalCode).HasColumnName("PostalCode").HasMaxLength(6).IsFixedLength().IsUnicode(false);
            address.Property(a => a.City).HasColumnName("City").HasMaxLength(Address.CityMaxLength);
        });
    }
}
