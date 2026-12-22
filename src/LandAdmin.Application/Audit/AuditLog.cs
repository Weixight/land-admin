using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Domain.Audit;

namespace LandAdmin.Application.Audit;

/// <summary>Adds an audit entry for the current user and tenant. It is saved with the caller's SaveChanges.</summary>
public sealed class AuditLog(IApplicationDbContext db, ITenantContext tenant, ICurrentUser user)
{
    public void Record(string action, string entityType, string? entityId, string? remarks = null) =>
        db.AuditEntries.Add(new AuditEntry(tenant.TenantId, user.UserId, action, entityType, entityId, remarks));

    /// <summary>For actions on a tenant made from outside it, such as a platform admin creating one.</summary>
    public void RecordFor(Guid tenantId, string action, string entityType, string? entityId, string? remarks = null) =>
        db.AuditEntries.Add(new AuditEntry(tenantId, user.UserId, action, entityType, entityId, remarks));

    /// <summary>For actions outside any tenant, such as someone creating their account.</summary>
    public void RecordForUser(Guid userId, string action) =>
        db.AuditEntries.Add(new AuditEntry(null, userId, action, "User", userId.ToString()));
}
