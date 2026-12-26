using LandAdmin.Domain.Audit;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Identity;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Common.Interfaces;

/// <summary>
/// The data the use cases read and write. Implemented by the EF Core context in Infrastructure, which
/// also applies the tenant filter: tenant-owned sets only show rows of the request's tenant.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantMembership> TenantMemberships { get; }
    DbSet<AuditEntry> AuditEntries { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PhoneOtp> PhoneOtps { get; }
    DbSet<LandUnit> LandUnits { get; }
    DbSet<BoundarySurvey> BoundarySurveys { get; }
    DbSet<PaperPlan> PaperPlans { get; }
    DbSet<StoredFile> StoredFiles { get; }
    DbSet<Subscriber> Subscribers { get; }
    DbSet<Allocation> Allocations { get; }
    DbSet<Payment> Payments { get; }

    /// <summary>Memberships in every tenant, with the tenant filter lifted. Only for a caller's own rows.</summary>
    IQueryable<TenantMembership> MembershipsInAllTenants { get; }

    /// <summary>Subscribers in every estate, with the tenant filter lifted. Only for finding which estates a caller belongs to.</summary>
    IQueryable<Subscriber> SubscribersInAllTenants { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
