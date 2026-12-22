using LandAdmin.Domain.Audit;
using LandAdmin.Domain.Identity;
using LandAdmin.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LandAdmin.Infrastructure.Persistence.Configurations;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        b.Property(u => u.KycStatus).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter("[PhoneNumber] IS NOT NULL");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_tokens");
        b.HasKey(t => t.Id);
        b.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        b.HasIndex(t => t.TokenHash).IsUnique();
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PhoneOtpConfiguration : IEntityTypeConfiguration<PhoneOtp>
{
    public void Configure(EntityTypeBuilder<PhoneOtp> b)
    {
        b.ToTable("phone_otps");
        b.HasKey(o => o.Id);
        b.Property(o => o.PhoneNumber).HasMaxLength(20).IsRequired();
        b.Property(o => o.CodeHash).HasMaxLength(64).IsRequired();
        b.HasIndex(o => new { o.UserId, o.CreatedAt });
        b.HasOne<AppUser>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.ToTable("audit_entries");
        b.HasKey(a => a.Id);
        b.Property(a => a.Action).HasMaxLength(80).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(80).IsRequired();
        b.Property(a => a.EntityId).HasMaxLength(80);
        b.Property(a => a.Remarks).HasMaxLength(2000);
        b.HasIndex(a => new { a.TenantId, a.CreatedAt });
    }
}
