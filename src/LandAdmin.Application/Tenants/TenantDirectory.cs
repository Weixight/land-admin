using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Tenants;

/// <summary>The ministries and estates on the platform, and the ones the caller belongs to.</summary>
public sealed class TenantDirectory(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    IIdentityService identity,
    ICurrentUser current,
    AuditLog audit)
{
    public sealed record ActiveTenant(Guid Id, string Slug);

    /// <summary>Public list of active tenants, for the workspace picker and the estate directory.</summary>
    public async Task<IReadOnlyList<TenantDto>> ListAsync(string? kind, CancellationToken ct)
    {
        var query = db.Tenants.AsNoTracking().Where(t => t.IsActive);
        if (Enum.TryParse<TenantKind>(kind, ignoreCase: true, out var k)) query = query.Where(t => t.Kind == k);
        var list = await query.OrderBy(t => t.Kind).ThenBy(t => t.Name).ToListAsync(ct);
        return await ToDtosAsync(list, ct);
    }

    public async Task<Result<TenantDto>> GetAsync(string slug, CancellationToken ct)
    {
        var t = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug.ToLower() && x.IsActive, ct);
        return t is null ? Error.NotFound($"No active tenant '{slug}'.") : (await ToDtosAsync([t], ct))[0];
    }

    /// <summary>Looks up the tenant a request names, for the tenant middleware.</summary>
    public Task<ActiveTenant?> FindActiveAsync(string slug, CancellationToken ct) =>
        db.Tenants.AsNoTracking()
            .Where(t => t.Slug == slug && t.IsActive)
            .Select(t => new ActiveTenant(t.Id, t.Slug))
            .FirstOrDefaultAsync(ct);

    /// <summary>A platform administrator creates a ministry or estate and names its first administrator.</summary>
    public async Task<Result<TenantDto>> CreateAsync(CreateTenantRequest req, CancellationToken ct)
    {
        if (tenantContext.TenantId is not null)
            return Error.BadRequest($"Create a tenant without the {TenantHeader.Name} header.");
        if (!Enum.TryParse<TenantKind>(req.Kind, ignoreCase: true, out var kind))
            return Error.Validation("kind", "Kind must be StateMinistry or PrivateEstate.");

        Guid? parentId = null;
        if (!string.IsNullOrWhiteSpace(req.ParentStateSlug))
        {
            parentId = await db.Tenants.Where(t => t.Slug == req.ParentStateSlug && t.Kind == TenantKind.StateMinistry)
                .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            if (parentId is null) return Error.Validation("parentStateSlug", "No state ministry with that slug.");
        }

        var admin = await identity.FindByEmailAsync(req.AdministratorEmail ?? "", ct);
        if (admin is null) return Error.Validation("administratorEmail", "The administrator must sign up first.");
        if (await db.Tenants.AnyAsync(t => t.Slug == req.Slug, ct)) return Error.Conflict("That slug is taken.");

        Tenant tenant;
        try
        {
            tenant = new Tenant(req.Slug, req.Name, kind, req.Branding.ToDomain(), kind == TenantKind.PrivateEstate ? parentId : null);
        }
        catch (ArgumentException e)
        {
            return Error.Validation(e.ParamName ?? "tenant", e.Message.Split(" (Parameter")[0]);
        }

        db.Tenants.Add(tenant);
        tenantContext.Set(tenant.Id, tenant.Slug);
        db.TenantMemberships.Add(new TenantMembership(tenant.Id, admin.Id, TenantRole.Administrator, grantedByUserId: null));
        audit.RecordFor(tenant.Id, "tenant.created", "Tenant", tenant.Id.ToString(), $"{kind}: {tenant.Name}");
        audit.RecordFor(tenant.Id, "member.role_granted", "User", admin.Id.ToString(), TenantRole.Administrator.ToString());
        await db.SaveChangesAsync(ct);

        return (await ToDtosAsync([tenant], ct))[0];
    }

    /// <summary>Every tenant the caller belongs to, with their roles in each. Drives the workspace switch.</summary>
    public async Task<IReadOnlyList<WorkspaceDto>> MyWorkspacesAsync(CancellationToken ct)
    {
        if (current.UserId is not { } userId) return [];
        var memberships = await db.MembershipsInAllTenants.AsNoTracking().Where(m => m.UserId == userId).ToListAsync(ct);

        var tenantIds = memberships.Select(m => m.TenantId).Distinct().ToList();
        var tenants = await db.Tenants.AsNoTracking().Where(t => tenantIds.Contains(t.Id) && t.IsActive).ToListAsync(ct);
        var dtos = await ToDtosAsync(tenants, ct);

        return dtos
            .Select(t => new WorkspaceDto(t, memberships.Where(m => m.TenantId == t.Id).Select(m => m.Role.ToString()).Order().ToList()))
            .OrderBy(w => w.Tenant.Kind).ThenBy(w => w.Tenant.Name)
            .ToList();
    }

    private async Task<IReadOnlyList<TenantDto>> ToDtosAsync(IReadOnlyCollection<Tenant> tenants, CancellationToken ct)
    {
        var parentIds = tenants.Where(t => t.ParentStateTenantId is not null).Select(t => t.ParentStateTenantId!.Value).Distinct().ToList();
        var parents = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Tenants.AsNoTracking().Where(t => parentIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Slug, ct);

        return tenants.Select(t => t.ToDto(t.ParentStateTenantId is { } p && parents.TryGetValue(p, out var s) ? s : null)).ToList();
    }
}
