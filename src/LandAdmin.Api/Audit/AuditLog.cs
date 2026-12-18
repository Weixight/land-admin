using LandAdmin.Domain.Audit;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Tenancy;
using LandAdmin.Api.Tenancy;

namespace LandAdmin.Api.Audit;

/// <summary>Adds an audit entry for the current user and tenant. It is saved with the caller's SaveChanges.</summary>
internal sealed class AuditLog(LandAdminDbContext db, ITenantContext tenant, CurrentUser user)
{
    public void Record(string action, string entityType, string? entityId, string? remarks = null) =>
        db.AuditEntries.Add(new AuditEntry(tenant.TenantId, user.UserId, action, entityType, entityId, remarks));

    /// <summary>For actions on a tenant made from outside it, such as a platform admin creating one.</summary>
    public void RecordFor(Guid tenantId, string action, string entityType, string? entityId, string? remarks = null) =>
        db.AuditEntries.Add(new AuditEntry(tenantId, user.UserId, action, entityType, entityId, remarks));
}
