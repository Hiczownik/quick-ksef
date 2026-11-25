using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Contractors;

namespace QuickKsef.Infrastructure.Persistence.Configurations;

internal sealed class ContractorConfiguration : IEntityTypeConfiguration<Contractor>
{
    public void Configure(EntityTypeBuilder<Contractor> builder)
    {
        builder.ToTable("Contractors");

        builder.HasKey(c => c.Id);

        // A NIP appears at most once in each user's list. Different users can have the same contractor.
        builder.HasIndex(c => new { c.OwnerId, c.Nip }).IsUnique();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(c => c.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(c => c.Name).HasMaxLength(ContractorDetails.NameMaxLength);

        builder.Property(c => c.Nip)
            .HasConversion(nip => nip.Value, value => Nip.Create(value).Value)
            .HasMaxLength(10).IsFixedLength().IsUnicode(false);

        builder.ComplexProperty(c => c.Address, address =>
        {
            address.Property(a => a.Street).HasColumnName("Street").HasMaxLength(Address.StreetMaxLength);
            address.Property(a => a.PostalCode).HasColumnName("PostalCode").HasMaxLength(6).IsFixedLength().IsUnicode(false);
            address.Property(a => a.City).HasColumnName("City").HasMaxLength(Address.CityMaxLength);
        });
    }
}
