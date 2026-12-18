using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Tenancy;

/// <summary>One role that one user holds in one tenant.</summary>
public sealed class TenantMembership : Entity, ITenantOwned
{
    private TenantMembership() { }

    public TenantMembership(Guid tenantId, Guid userId, TenantRole role, Guid? grantedByUserId)
    {
        TenantId = tenantId;
        UserId = userId;
        Role = role;
        GrantedByUserId = grantedByUserId;
    }

    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public TenantRole Role { get; private set; }
    public Guid? GrantedByUserId { get; private set; }
}
