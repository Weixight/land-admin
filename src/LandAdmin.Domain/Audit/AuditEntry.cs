using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Audit;

/// <summary>
/// An append-only record of who did what, when and with what remarks. Entries are never
/// updated or deleted. TenantId is empty for platform-level actions such as creating a tenant.
/// </summary>
public sealed class AuditEntry : Entity
{
    private AuditEntry() { }

    public AuditEntry(Guid? tenantId, Guid? actorUserId, string action, string entityType, string? entityId, string? remarks = null)
    {
        TenantId = tenantId;
        ActorUserId = actorUserId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        Remarks = remarks;
    }

    public Guid? TenantId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string Action { get; private set; } = "";
    public string EntityType { get; private set; } = "";
    public string? EntityId { get; private set; }
    public string? Remarks { get; private set; }
}
