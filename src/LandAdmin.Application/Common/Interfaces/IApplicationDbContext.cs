using LandAdmin.Domain.Audit;
using LandAdmin.Domain.Files;
using LandAdmin.Domain.Identity;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Companies;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Common.Interfaces;

/// <summary>
/// The data the use cases read and write. Implemented by the EF Core context in Infrastructure.
/// </summary>
public interface IApplicationDbContext
{
    /// <summary>Holds one row once the app is set up, and none before.</summary>
    DbSet<Company> Companies { get; }
    DbSet<CompanyMembership> CompanyMemberships { get; }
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
    DbSet<Realtor> Realtors { get; }
    DbSet<CommissionPayout> CommissionPayouts { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
