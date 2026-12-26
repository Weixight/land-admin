using System.Linq.Expressions;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Domain.Audit;
using LandAdmin.Domain.Common;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Identity;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Infrastructure.Persistence;

public sealed class LandAdminDbContext(DbContextOptions<LandAdminDbContext> options, ITenantContext tenant)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IApplicationDbContext
{
    public const string TenantFilter = "Tenant";

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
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

    public IQueryable<TenantMembership> MembershipsInAllTenants => TenantMemberships.IgnoreQueryFilters([TenantFilter]);

    public IQueryable<Subscriber> SubscribersInAllTenants => Subscribers.IgnoreQueryFilters([TenantFilter]);

    Task<int> IApplicationDbContext.SaveChangesAsync(CancellationToken ct) => SaveChangesAsync(ct);

    /// <summary>
    /// Read by the query filters on every query. With no tenant set, tenant-owned tables return
    /// nothing: forgetting to set a tenant fails closed, never open.
    /// </summary>
    internal Guid CurrentTenantId => tenant.TenantId ?? Guid.Empty;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(LandAdminDbContext).Assembly);

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (!typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null)
                continue;

            var e = Expression.Parameter(entityType.ClrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(e, nameof(ITenantOwned.TenantId)),
                    Expression.Property(Expression.Constant(this), nameof(CurrentTenantId))),
                e);
            builder.Entity(entityType.ClrType).HasQueryFilter(TenantFilter, filter);
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenantWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardTenantWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Refuses to write a tenant-owned record into any tenant but the current one.</summary>
    private void GuardTenantWrites()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
            if (tenant.TenantId is null || entry.Entity.TenantId != tenant.TenantId)
                throw new CrossTenantWriteException(entry.Entity.GetType().Name, entry.Entity.TenantId, tenant.TenantId);
        }

        foreach (var entry in ChangeTracker.Entries<AuditEntry>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Audit entries are append-only.");
        }
    }
}

public sealed class CrossTenantWriteException(string entity, Guid recordTenant, Guid? currentTenant)
    : InvalidOperationException($"Refused to write {entity} for tenant {recordTenant} while working in tenant {currentTenant?.ToString() ?? "(none)"}.");
