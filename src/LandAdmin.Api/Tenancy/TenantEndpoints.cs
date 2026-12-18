using LandAdmin.Api.Audit;
using LandAdmin.Api.Common;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Api.Tenancy;

internal static class TenantEndpoints
{
    public static void MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var tenants = app.MapGroup("/api/tenants").WithTags("Tenants");
        tenants.MapGet("/", ListTenants).AllowAnonymous();
        tenants.MapGet("/{slug}", GetTenant).AllowAnonymous();
        tenants.MapPost("/", CreateTenant).RequireAuthorization().RequirePlatformAdmin();

        app.MapGet("/api/me/workspaces", MyWorkspaces).WithTags("Tenants").RequireAuthorization();

        var inTenant = app.MapGroup("/api/tenant").WithTags("Tenant members").RequireAuthorization();
        inTenant.MapPost("/join", Join).RequireTenant();
        inTenant.MapGet("/members", ListMembers).RequireTenant(TenantRole.Administrator);
        inTenant.MapPost("/members", GrantRole).RequireTenant(TenantRole.Administrator);
        inTenant.MapDelete("/members/{userId:guid}/roles/{role}", RevokeRole).RequireTenant(TenantRole.Administrator);
        inTenant.MapGet("/audit", RecentAudit).RequireTenant(TenantRole.Administrator, TenantRole.Approver);
    }

    /// <summary>Public list of active tenants, for the workspace picker and the estate directory.</summary>
    private static async Task<IReadOnlyList<TenantDto>> ListTenants(LandAdminDbContext db, string? kind, CancellationToken ct)
    {
        var query = db.Tenants.AsNoTracking().Where(t => t.IsActive);
        if (Enum.TryParse<TenantKind>(kind, ignoreCase: true, out var k)) query = query.Where(t => t.Kind == k);
        var list = await query.OrderBy(t => t.Kind).ThenBy(t => t.Name).ToListAsync(ct);
        return await ToDtos(db, list, ct);
    }

    private static async Task<IResult> GetTenant(string slug, LandAdminDbContext db, CancellationToken ct)
    {
        var t = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == slug.ToLower() && x.IsActive, ct);
        return t is null ? Problems.NotFound($"No active tenant '{slug}'.") : Results.Ok((await ToDtos(db, [t], ct))[0]);
    }

    private static async Task<IResult> CreateTenant(CreateTenantRequest req, LandAdminDbContext db, TenantContext tenantContext,
        UserManager<AppUser> users, AuditLog audit, CancellationToken ct)
    {
        if (tenantContext.TenantId is not null)
            return Problems.BadRequest($"Create a tenant without the {TenantHeader.Name} header.");
        if (!Enum.TryParse<TenantKind>(req.Kind, ignoreCase: true, out var kind))
            return Problems.Validation("kind", "Kind must be StateMinistry or PrivateEstate.");

        Guid? parentId = null;
        if (!string.IsNullOrWhiteSpace(req.ParentStateSlug))
        {
            parentId = await db.Tenants.Where(t => t.Slug == req.ParentStateSlug && t.Kind == TenantKind.StateMinistry)
                .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
            if (parentId is null) return Problems.Validation("parentStateSlug", "No state ministry with that slug.");
        }

        var admin = await users.FindByEmailAsync(req.AdministratorEmail ?? "");
        if (admin is null) return Problems.Validation("administratorEmail", "The administrator must sign up first.");
        if (await db.Tenants.AnyAsync(t => t.Slug == req.Slug, ct)) return Problems.Conflict("That slug is taken.");

        Tenant tenant;
        try
        {
            tenant = new Tenant(req.Slug, req.Name, kind, req.Branding.ToDomain(), kind == TenantKind.PrivateEstate ? parentId : null);
        }
        catch (ArgumentException e)
        {
            return Problems.Validation(e.ParamName ?? "tenant", e.Message.Split(" (Parameter")[0]);
        }

        db.Tenants.Add(tenant);
        tenantContext.Set(tenant.Id, tenant.Slug);
        db.TenantMemberships.Add(new TenantMembership(tenant.Id, admin.Id, TenantRole.Administrator, grantedByUserId: null));
        audit.RecordFor(tenant.Id, "tenant.created", "Tenant", tenant.Id.ToString(), $"{kind}: {tenant.Name}");
        audit.RecordFor(tenant.Id, "member.role_granted", "User", admin.Id.ToString(), TenantRole.Administrator.ToString());
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/tenants/{tenant.Slug}", (await ToDtos(db, [tenant], ct))[0]);
    }

    /// <summary>Every tenant the caller belongs to, across tenants: the one place the tenant filter is lifted, for the caller's own rows only.</summary>
    private static async Task<IReadOnlyList<WorkspaceDto>> MyWorkspaces(LandAdminDbContext db, CurrentUser current, CancellationToken ct)
    {
        var userId = current.UserId!.Value;
        var memberships = await db.TenantMemberships.IgnoreQueryFilters([LandAdminDbContext.TenantFilter]).AsNoTracking()
            .Where(m => m.UserId == userId)
            .ToListAsync(ct);

        var tenantIds = memberships.Select(m => m.TenantId).Distinct().ToList();
        var tenants = await db.Tenants.AsNoTracking().Where(t => tenantIds.Contains(t.Id) && t.IsActive).ToListAsync(ct);
        var dtos = await ToDtos(db, tenants, ct);

        return dtos
            .Select(t => new WorkspaceDto(t, memberships.Where(m => m.TenantId == t.Id).Select(m => m.Role.ToString()).Order().ToList()))
            .OrderBy(w => w.Tenant.Kind).ThenBy(w => w.Tenant.Name)
            .ToList();
    }

    /// <summary>A member of the public adds a public role (citizen, land owner, surveyor, lawyer) in this tenant.</summary>
    private static async Task<IResult> Join(JoinTenantRequest req, LandAdminDbContext db, ITenantContext tenant, CurrentUser current,
        AuditLog audit, CancellationToken ct)
    {
        if (!Enum.TryParse<TenantRole>(req.Role, ignoreCase: true, out var role) || role.IsStaff())
            return Problems.Validation("role", "You can join as Citizen, LandOwner, Surveyor or Lawyer. Staff roles are granted by an administrator.");

        if (current.Roles.Contains(role)) return Results.NoContent();

        db.TenantMemberships.Add(new TenantMembership(tenant.TenantId!.Value, current.UserId!.Value, role, grantedByUserId: current.UserId));
        audit.Record("member.joined", "User", current.UserId.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IReadOnlyList<MemberDto>> ListMembers(LandAdminDbContext db, CancellationToken ct)
    {
        var rows = await db.TenantMemberships.AsNoTracking()
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { u.Id, u.FullName, u.Email, m.Role })
            .ToListAsync(ct);

        return rows.GroupBy(r => new { r.Id, r.FullName, r.Email })
            .Select(g => new MemberDto(g.Key.Id, g.Key.FullName, g.Key.Email ?? "", g.Select(x => x.Role.ToString()).Order().ToList()))
            .OrderBy(m => m.FullName)
            .ToList();
    }

    private static async Task<IResult> GrantRole(GrantRoleRequest req, LandAdminDbContext db, ITenantContext tenant, CurrentUser current,
        UserManager<AppUser> users, AuditLog audit, CancellationToken ct)
    {
        if (!Enum.TryParse<TenantRole>(req.Role, ignoreCase: true, out var role))
            return Problems.Validation("role", "Unknown role.");

        var user = await users.FindByEmailAsync(req.Email ?? "");
        if (user is null) return Problems.Validation("email", "No account with that email. Ask them to sign up first.");

        if (await db.TenantMemberships.AnyAsync(m => m.UserId == user.Id && m.Role == role, ct))
            return Results.NoContent();

        db.TenantMemberships.Add(new TenantMembership(tenant.TenantId!.Value, user.Id, role, current.UserId));
        audit.Record("member.role_granted", "User", user.Id.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RevokeRole(Guid userId, string role, LandAdminDbContext db, AuditLog audit, CancellationToken ct)
    {
        if (!Enum.TryParse<TenantRole>(role, ignoreCase: true, out var r)) return Problems.Validation("role", "Unknown role.");

        var membership = await db.TenantMemberships.FirstOrDefaultAsync(m => m.UserId == userId && m.Role == r, ct);
        if (membership is null) return Problems.NotFound("That member does not hold that role here.");

        if (r == TenantRole.Administrator &&
            await db.TenantMemberships.CountAsync(m => m.Role == TenantRole.Administrator, ct) == 1)
            return Problems.Conflict("A tenant must keep at least one administrator.");

        db.TenantMemberships.Remove(membership);
        audit.Record("member.role_revoked", "User", userId.ToString(), r.ToString());
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RecentAudit(LandAdminDbContext db, ITenantContext tenant, int? take, CancellationToken ct)
    {
        var rows = await db.AuditEntries.AsNoTracking()
            .Where(a => a.TenantId == tenant.TenantId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(take ?? 50, 1, 200))
            .Select(a => new { a.CreatedAt, a.ActorUserId, a.Action, a.EntityType, a.EntityId, a.Remarks })
            .ToListAsync(ct);
        return Results.Ok(rows);
    }

    private static async Task<IReadOnlyList<TenantDto>> ToDtos(LandAdminDbContext db, IReadOnlyCollection<Tenant> tenants, CancellationToken ct)
    {
        var parentIds = tenants.Where(t => t.ParentStateTenantId is not null).Select(t => t.ParentStateTenantId!.Value).Distinct().ToList();
        var parents = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Tenants.AsNoTracking().Where(t => parentIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Slug, ct);

        return tenants.Select(t => t.ToDto(t.ParentStateTenantId is { } p && parents.TryGetValue(p, out var s) ? s : null)).ToList();
    }
}
