using System.Globalization;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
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
        b.Property(l => l.Use).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.OutlineGrid).HasConversion<string>().HasMaxLength(20);
        b.Property(l => l.Outline).HasConversion(
            v => WriteOutline(v!),
            v => ReadOutline(v),
            new ValueComparer<IReadOnlyList<PlanePoint>>((a, c) => a == c || (a != null && c != null && a.SequenceEqual(c)), v => v.Count, v => v.ToList()));
        b.Property(l => l.Block).HasMaxLength(20);
        b.Property(l => l.Reference).HasMaxLength(60).IsRequired();
        b.Property(l => l.Name).HasMaxLength(200).IsRequired();
        b.Property(l => l.PlotSizeName).HasMaxLength(60);
        b.Property(l => l.RowVersion).IsRowVersion();
        b.HasIndex(l => new { l.TenantId, l.Reference }).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LandUnit>().WithMany().HasForeignKey(l => l.ParentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<BoundarySurvey>().WithMany().HasForeignKey(l => l.SignedSurveyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PaperPlan>().WithMany().HasForeignKey(l => l.AdoptedPlanId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Allocation>().WithMany().HasForeignKey(l => l.AllocationId).OnDelete(DeleteBehavior.Restrict);
    }

    private static string WriteOutline(IReadOnlyList<PlanePoint> corners) =>
        string.Join(';', corners.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.East:0.####} {p.North:0.####}")));

    private static IReadOnlyList<PlanePoint> ReadOutline(string text) => text.Split(';').Select(ParsePoint).ToList();

    private static PlanePoint ParsePoint(string text)
    {
        var space = text.IndexOf(' ');
        return new PlanePoint(double.Parse(text.AsSpan(0, space), CultureInfo.InvariantCulture), double.Parse(text.AsSpan(space + 1), CultureInfo.InvariantCulture));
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

internal sealed class PaperPlanConfiguration : IEntityTypeConfiguration<PaperPlan>
{
    public void Configure(EntityTypeBuilder<PaperPlan> b)
    {
        b.ToTable("paper_plans");
        b.HasKey(p => p.Id);
        b.Property(p => p.PlanNumber).HasMaxLength(80);
        b.Property(p => p.SurveyorName).HasMaxLength(200);
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.Grid).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.RowVersion).IsRowVersion();
        b.HasIndex(p => new { p.TenantId, p.LandUnitId });
        b.HasIndex(p => p.FileId).IsUnique();
        b.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LandUnit>().WithMany().HasForeignKey(p => p.LandUnitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StoredFile>().WithMany().HasForeignKey(p => p.FileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(p => p.ImportedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsMany(p => p.Corners, c =>
        {
            c.ToTable("paper_plan_corners");
            c.WithOwner().HasForeignKey("PlanId");
            c.HasKey("PlanId", nameof(PlanCorner.Sequence));
            c.Property(x => x.Sequence).ValueGeneratedNever();
            c.Property(x => x.Label).HasMaxLength(20).IsRequired();
            c.Ignore(x => x.Position);
        });
        b.Navigation(p => p.Corners).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> b)
    {
        b.ToTable("stored_files");
        b.HasKey(f => f.Id);
        b.Property(f => f.Name).HasMaxLength(200).IsRequired();
        b.Property(f => f.ContentType).HasMaxLength(60).IsRequired();
        b.HasOne<Tenant>().WithMany().HasForeignKey(f => f.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(f => f.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
