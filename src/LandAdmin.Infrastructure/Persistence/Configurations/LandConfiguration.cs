using LandAdmin.Domain.Land;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LandAdmin.Infrastructure.Persistence.Configurations;

internal sealed class LandUnitConfiguration : IEntityTypeConfiguration<LandUnit>
{
    public void Configure(EntityTypeBuilder<LandUnit> b)
    {
        b.ToTable("land_units");
        b.HasKey(l => l.Id);
        b.Property(l => l.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.Basis).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.Reference).HasMaxLength(60).IsRequired();
        b.Property(l => l.Name).HasMaxLength(200).IsRequired();
        b.Property(l => l.PlotSizeName).HasMaxLength(60);
        b.Property(l => l.RowVersion).IsRowVersion();
        b.HasIndex(l => new { l.TenantId, l.Reference }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LandUnit>().WithMany().HasForeignKey(l => l.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BoundarySurvey>().WithMany().HasForeignKey(l => l.SignedSurveyId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class BoundarySurveyConfiguration : IEntityTypeConfiguration<BoundarySurvey>
{
    public void Configure(EntityTypeBuilder<BoundarySurvey> b)
    {
        b.ToTable("boundary_surveys");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Grade).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
        b.Property(s => s.ClosingFix).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Receiver).HasMaxLength(120);
        b.Property(s => s.CorrectionSource).HasMaxLength(200);
        b.Property(s => s.SurveyorName).HasMaxLength(200);
        b.Property(s => s.SurveyorLicence).HasMaxLength(60);
        b.Property(s => s.Remarks).HasMaxLength(1000);
        b.HasIndex(s => new { s.TenantId, s.LandUnitId });
        b.HasIndex(s => new { s.TenantId, s.Status, s.SouthLatitude, s.NorthLatitude });
        b.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LandUnit>().WithMany().HasForeignKey(s => s.LandUnitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(s => s.CapturedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsMany(s => s.Points, p =>
        {
            p.ToTable("survey_points");
            p.WithOwner().HasForeignKey("SurveyId");
            p.HasKey("SurveyId", nameof(SurveyPoint.Sequence));
            p.Property(x => x.Sequence).ValueGeneratedNever();
            p.Property(x => x.Label).HasMaxLength(20).IsRequired();
            p.Property(x => x.Fix).HasConversion<string>().HasMaxLength(20);
            p.Ignore(x => x.Position);
        });
        b.Navigation(s => s.Points).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
