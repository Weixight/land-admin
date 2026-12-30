using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Audit;
using LandAdmin.Domain.Common;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Identity;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Companies;
using LandAdmin.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Infrastructure.Persistence;

public sealed class LandAdminDbContext(DbContextOptions<LandAdminDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IApplicationDbContext
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanyMembership> CompanyMemberships => Set<CompanyMembership>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PhoneOtp> PhoneOtps => Set<PhoneOtp>();
    public DbSet<LandUnit> LandUnits => Set<LandUnit>();
    public DbSet<BoundarySurvey> BoundarySurveys => Set<BoundarySurvey>();
    public DbSet<PaperPlan> PaperPlans => Set<PaperPlan>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Subscriber> Subscribers => Set<Subscriber>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Realtor> Realtors => Set<Realtor>();
    public DbSet<CommissionPayout> CommissionPayouts => Set<CommissionPayout>();

    Task<int> IApplicationDbContext.SaveChangesAsync(CancellationToken ct) => SaveChangesAsync(ct);

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(LandAdminDbContext).Assembly);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAuditTrail();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAuditTrail();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void GuardAuditTrail()
    {
        if (ChangeTracker.Entries<AuditEntry>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Audit entries are append-only.");
    }
}
