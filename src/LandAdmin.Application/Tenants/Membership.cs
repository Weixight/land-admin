using LandAdmin.Application.Audit;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Tenants;

/// <summary>Who belongs to the current tenant, with which roles, and the tenant's audit trail.</summary>
public sealed class Membership(
    IApplicationDbContext db,
    ITenantContext tenant,
    IIdentityService identity,
    ICurrentUser current,
    AuditLog audit)
{
    /// <summary>The caller's roles in the current tenant.</summary>
    public async Task<IReadOnlyList<TenantRole>> RolesOfAsync(Guid userId, CancellationToken ct) =>
        await db.TenantMemberships.AsNoTracking().Where(m => m.UserId == userId).Select(m => m.Role).ToListAsync(ct);

    /// <summary>A member of the public adds a public role (citizen, land owner, surveyor, lawyer) in this tenant.</summary>
    public async Task<Result> JoinAsync(JoinTenantRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId || tenant.TenantId is not { } tenantId) return Error.Unauthorized();
        if (!Enum.TryParse<TenantRole>(req.Role, ignoreCase: true, out var role) || role.IsStaff())
            return Error.Validation("role", "You can join as Citizen, LandOwner, Surveyor or Lawyer. Staff roles are granted by an administrator.");

        if (current.Roles.Contains(role)) return Result.Ok();

        db.TenantMemberships.Add(new TenantMembership(tenantId, userId, role, grantedByUserId: userId));
        audit.Record("member.joined", "User", userId.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<MemberDto>> ListAsync(CancellationToken ct)
    {
        var rows = await db.TenantMemberships.AsNoTracking().Select(m => new { m.UserId, m.Role }).ToListAsync(ct);
        var users = (await identity.FindManyAsync(rows.Select(r => r.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);

        return rows.Where(r => users.ContainsKey(r.UserId))
            .GroupBy(r => r.UserId)
            .Select(g => new MemberDto(g.Key, users[g.Key].FullName, users[g.Key].Email, g.Select(x => x.Role.ToString()).Order().ToList()))
            .OrderBy(m => m.FullName)
            .ToList();
    }

    public async Task<Result> GrantAsync(GrantRoleRequest req, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Error.BadRequest($"This call needs the {TenantHeader.Name} header.");
        if (!Enum.TryParse<TenantRole>(req.Role, ignoreCase: true, out var role)) return Error.Validation("role", "Unknown role.");

        var user = await identity.FindByEmailAsync(req.Email ?? "", ct);
        if (user is null) return Error.Validation("email", "No account with that email. Ask them to sign up first.");

        if (await db.TenantMemberships.AnyAsync(m => m.UserId == user.Id && m.Role == role, ct)) return Result.Ok();

        db.TenantMemberships.Add(new TenantMembership(tenantId, user.Id, role, current.UserId));
        audit.Record("member.role_granted", "User", user.Id.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> RevokeAsync(Guid userId, string role, CancellationToken ct)
    {
        if (!Enum.TryParse<TenantRole>(role, ignoreCase: true, out var r)) return Error.Validation("role", "Unknown role.");

        var membership = await db.TenantMemberships.FirstOrDefaultAsync(m => m.UserId == userId && m.Role == r, ct);
        if (membership is null) return Error.NotFound("That member does not hold that role here.");

        if (r == TenantRole.Administrator &&
            await db.TenantMemberships.CountAsync(m => m.Role == TenantRole.Administrator, ct) == 1)
            return Error.Conflict("A tenant must keep at least one administrator.");

        db.TenantMemberships.Remove(membership);
        audit.Record("member.role_revoked", "User", userId.ToString(), r.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<AuditEntryDto>> RecentActivityAsync(int? take, CancellationToken ct)
    {
        var rows = await db.AuditEntries.AsNoTracking()
            .Where(a => a.TenantId == tenant.TenantId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(Math.Clamp(take ?? 50, 1, 200))
            .ToListAsync(ct);

        var actorIds = rows.Where(a => a.ActorUserId is not null).Select(a => a.ActorUserId!.Value).Distinct().ToList();
        var names = (await identity.FindManyAsync(actorIds, ct)).ToDictionary(u => u.Id, u => u.FullName);

        return rows.Select(a => new AuditEntryDto(a.CreatedAt, a.ActorUserId,
                a.ActorUserId is { } id && names.TryGetValue(id, out var n) ? n : null,
                a.Action, a.EntityType, a.EntityId, a.Remarks))
            .ToList();
    }
}
