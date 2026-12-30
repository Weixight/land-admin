using LandAdmin.Domain.Land;
using LandAdmin.Domain.Companies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LandAdmin.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    /// <summary>Always 1, and unique: the database itself refuses a second company.</summary>
    public const string OnlyOne = "OnlyOne";

    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.ToTable("companies", t => t.HasCheckConstraint("CK_companies_OnlyOne", "[OnlyOne] = 1"));
        b.HasKey(c => c.Id);
        b.Property<byte>(OnlyOne).HasDefaultValue((byte)1).ValueGeneratedOnAdd();
        b.HasIndex(OnlyOne).IsUnique();
        b.Property(c => c.Name).HasMaxLength(Company.MaxName).IsRequired();
        b.Property(c => c.LegalName).HasMaxLength(Company.MaxName).IsRequired();
        b.Ignore(c => c.StandardPlotSize);
        b.Ignore(c => c.Commission);
        b.Property(c => c.CommissionRate).HasPrecision(5, 2);
        b.Property(c => c.CommissionTiming).HasConversion<string>().HasMaxLength(20);
        b.OwnsMany(c => c.PlotSizes, p =>
        {
            p.ToTable("plot_sizes");
            p.WithOwner().HasForeignKey("CompanyId");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.Property(x => x.Name).HasMaxLength(60).IsRequired();
            p.HasIndex("CompanyId", nameof(PlotSize.Name)).IsUnique();
        });
        b.Navigation(c => c.PlotSizes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CompanyMembershipConfiguration : IEntityTypeConfiguration<CompanyMembership>
{
    public void Configure(EntityTypeBuilder<CompanyMembership> b)
    {
        b.ToTable("company_memberships");
        b.HasKey(m => m.Id);
        b.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(m => new { m.UserId, m.Role }).IsUnique();
        b.HasOne<Identity.AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
