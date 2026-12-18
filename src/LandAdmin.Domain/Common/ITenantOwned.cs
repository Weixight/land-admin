namespace LandAdmin.Domain.Common;

/// <summary>
/// A record that belongs to exactly one tenant (a state ministry or a private estate).
/// The database context filters these by the current tenant on every query and refuses
/// to save one into another tenant.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
