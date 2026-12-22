using LandAdmin.Domain.Land;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LandAdmin.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(t => t.Id);
        b.Property(t => t.Slug).HasMaxLength(40).IsRequired();
        b.HasIndex(t => t.Slug).IsUnique();
        b.Property(t => t.Name).HasMaxLength(200).IsRequired();
        b.Property(t => t.Kind).HasConversion<string>().HasMaxLength(20);
        b.HasOne<Tenant>().WithMany().HasForeignKey(t => t.ParentStateTenantId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(t => t.StandardPlotSize);
        b.OwnsMany(t => t.PlotSizes, p =>
        {
            p.ToTable("plot_sizes");
            p.WithOwner().HasForeignKey("TenantId");
            p.HasKey(x => x.Id);
            p.Property(x => x.Id).ValueGeneratedNever();
            p.Property(x => x.Name).HasMaxLength(60).IsRequired();
            p.HasIndex("TenantId", nameof(PlotSize.Name)).IsUnique();
        });
        b.Navigation(t => t.PlotSizes).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.OwnsOne(t => t.Branding, o =>
        {
            o.Property(x => x.AppName).HasMaxLength(60).HasColumnName("brand_app_name");
            o.Property(x => x.GovernmentName).HasMaxLength(120).HasColumnName("brand_government_name");
            o.Property(x => x.AgencyName).HasMaxLength(160).HasColumnName("brand_agency_name");
            o.Property(x => x.Seal).HasMaxLength(8).HasColumnName("brand_seal");
            o.Property(x => x.Tagline).HasMaxLength(200).HasColumnName("brand_tagline");
            o.Property(x => x.PrimaryColor).HasMaxLength(9).HasColumnName("brand_primary_color");
        });
    }
}

internal sealed class TenantMembershipConfiguration : IEntityTypeConfiguration<TenantMembership>
{
    public void Configure(EntityTypeBuilder<TenantMembership> b)
    {
        b.ToTable("tenant_memberships");
        b.HasKey(m => m.Id);
        b.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(m => new { m.TenantId, m.UserId, m.Role }).IsUnique();
        b.HasIndex(m => m.UserId);
        b.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Identity.AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
