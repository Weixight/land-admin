using LandAdmin.Domain.Files;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LandAdmin.Infrastructure.Persistence.Configurations;

internal sealed class SubscriberConfiguration : IEntityTypeConfiguration<Subscriber>
{
    public void Configure(EntityTypeBuilder<Subscriber> b)
    {
        b.ToTable("subscribers");
        b.HasKey(s => s.Id);
        b.Property(s => s.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Name).HasMaxLength(200).IsRequired();
        b.Property(s => s.Phone).HasMaxLength(20).IsRequired();
        b.Property(s => s.Email).HasMaxLength(254);
        b.Property(s => s.Address).HasMaxLength(400);
        b.Property(s => s.ContactPerson).HasMaxLength(200);
        b.Property(s => s.NextOfKinName).HasMaxLength(200);
        b.Property(s => s.NextOfKinPhone).HasMaxLength(20);
        b.Property(s => s.FileNumber).HasMaxLength(60);
        b.HasIndex(s => new { s.TenantId, s.Name });
        b.HasIndex(s => s.Phone);
        b.HasIndex(s => new { s.TenantId, s.FileNumber }).IsUnique().HasFilter("[FileNumber] IS NOT NULL");
        b.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AllocationConfiguration : IEntityTypeConfiguration<Allocation>
{
    public void Configure(EntityTypeBuilder<Allocation> b)
    {
        b.ToTable("allocations");
        b.HasKey(a => a.Id);
        b.Property(a => a.FileNumber).HasMaxLength(60);
        b.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(a => a.Price).HasPrecision(18, 2);
        b.Property(a => a.FirstPayment).HasPrecision(18, 2);
        b.Ignore(a => a.Schedule);
        b.Property(a => a.Remarks).HasMaxLength(1000);
        b.Property(a => a.RowVersion).IsRowVersion();
        b.HasIndex(a => new { a.TenantId, a.Status });
        b.HasIndex(a => new { a.TenantId, a.FileNumber }).IsUnique().HasFilter("[FileNumber] IS NOT NULL");
        b.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subscriber>().WithMany().HasForeignKey(a => a.SubscriberId).OnDelete(DeleteBehavior.Restrict);
        b.OwnsMany(a => a.Parcels, p =>
        {
            p.ToTable("allocation_parcels");
            p.WithOwner().HasForeignKey("AllocationId");
            p.HasKey("AllocationId", nameof(AllocatedParcel.LandUnitId));
            p.Property(x => x.LandUnitId).ValueGeneratedNever();
            p.Property(x => x.Price).HasPrecision(18, 2);
            p.HasOne<LandUnit>().WithMany().HasForeignKey(x => x.LandUnitId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Navigation(a => a.Parcels).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("payments");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Amount).HasPrecision(18, 2);
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.Reference).HasMaxLength(100);
        b.Property(p => p.ReceivedInto).HasMaxLength(200);
        b.Property(p => p.Note).HasMaxLength(1000);
        b.Property(p => p.VoidReason).HasMaxLength(1000);
        b.HasIndex(p => new { p.TenantId, p.PaidOn });
        b.HasIndex(p => new { p.TenantId, p.Reference });
        b.OwnsOne(p => p.Payer, o =>
        {
            o.Property(x => x.Name).HasMaxLength(200).HasColumnName("payer_name");
            o.Property(x => x.Phone).HasMaxLength(20).HasColumnName("payer_phone");
            o.Property(x => x.Email).HasMaxLength(254).HasColumnName("payer_email");
            o.Property(x => x.Relationship).HasMaxLength(60).HasColumnName("payer_relationship");
            o.Property(x => x.Bank).HasMaxLength(120).HasColumnName("payer_bank");
            o.Property(x => x.AccountName).HasMaxLength(200).HasColumnName("payer_account_name");
        });
        b.Navigation(p => p.Payer).IsRequired();
        b.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Allocation>().WithMany().HasForeignKey(p => p.AllocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StoredFile>().WithMany().HasForeignKey(p => p.EvidenceFileId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(p => p.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
