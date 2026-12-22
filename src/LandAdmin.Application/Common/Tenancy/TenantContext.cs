namespace LandAdmin.Application.Common.Tenancy;

/// <summary>The tenant the current request works in. Set once per request from the X-Tenant header.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
    string? TenantSlug { get; }

    /// <summary>Sets the tenant. Setting a different one later in the same request throws.</summary>
    void Set(Guid tenantId, string slug);
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public string? TenantSlug { get; private set; }

    public void Set(Guid tenantId, string slug)
    {
        if (TenantId is not null && TenantId != tenantId)
            throw new InvalidOperationException("The tenant for this request is already set.");
        TenantId = tenantId;
        TenantSlug = slug;
    }
}
