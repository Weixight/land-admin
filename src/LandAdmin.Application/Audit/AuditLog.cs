using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Audit;

namespace LandAdmin.Application.Audit;

/// <summary>Adds an audit entry for the current user. It is saved with the caller's SaveChanges.</summary>
public sealed class AuditLog(IApplicationDbContext db, ICurrentUser user)
{
    /// <summary>What people do with their own accounts. Kept, but left out of the company's activity log.</summary>
    public const string AccountActions = "user.";

    public void Record(string action, string entityType, string? entityId, string? remarks = null) =>
        RecordFor(user.UserId, action, entityType, entityId, remarks);

    /// <summary>For someone who is not signed in yet, such as the person setting the company up.</summary>
    public void RecordFor(Guid? userId, string action, string entityType, string? entityId, string? remarks = null) =>
        db.AuditEntries.Add(new AuditEntry(userId, action, entityType, entityId, remarks));

    /// <summary>For what someone does with their own account, such as creating it.</summary>
    public void RecordForUser(Guid userId, string action) => RecordFor(userId, AccountActions + action, "User", userId.ToString());
}
