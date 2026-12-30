using LandAdmin.Application.Audit;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Companies;

/// <summary>Who has which roles in the company, and its audit trail.</summary>
public sealed class Membership(
    IApplicationDbContext db,
    IIdentityService identity,
    ICurrentUser current,
    AuditLog audit)
{
    /// <summary>The caller's roles in the company.</summary>
    public async Task<IReadOnlyList<CompanyRole>> RolesOfAsync(Guid userId, CancellationToken ct) =>
        await db.CompanyMemberships.AsNoTracking().Where(m => m.UserId == userId).Select(m => m.Role).ToListAsync(ct);

    /// <summary>A member of the public adds a public role (citizen, land owner, surveyor, lawyer).</summary>
    public async Task<Result> JoinAsync(JoinRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (!Enum.TryParse<CompanyRole>(req.Role, ignoreCase: true, out var role) || role.IsStaff())
            return Error.Validation("role", "You can join as Citizen, LandOwner, Surveyor or Lawyer. Staff roles are granted by an administrator.");

        if (current.Roles.Contains(role)) return Result.Ok();

        db.CompanyMemberships.Add(new CompanyMembership(userId, role, grantedByUserId: userId));
        audit.Record("member.joined", "User", userId.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<MemberDto>> ListAsync(CancellationToken ct)
    {
        var rows = await db.CompanyMemberships.AsNoTracking().Select(m => new { m.UserId, m.Role }).ToListAsync(ct);
        var users = (await identity.FindManyAsync(rows.Select(r => r.UserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);

        return rows.Where(r => users.ContainsKey(r.UserId))
            .GroupBy(r => r.UserId)
            .Select(g => new MemberDto(g.Key, users[g.Key].FullName, users[g.Key].Email, g.Select(x => x.Role.ToString()).Order().ToList()))
            .OrderBy(m => m.FullName)
            .ToList();
    }

    public async Task<Result> GrantAsync(GrantRoleRequest req, CancellationToken ct)
    {
        if (!Enum.TryParse<CompanyRole>(req.Role, ignoreCase: true, out var role)) return Error.Validation("role", "Unknown role.");

        var user = await identity.FindByEmailAsync(req.Email ?? "", ct);
        if (user is null) return Error.Validation("email", "No account with that email. Ask them to sign up first.");

        if (await db.CompanyMemberships.AnyAsync(m => m.UserId == user.Id && m.Role == role, ct)) return Result.Ok();

        db.CompanyMemberships.Add(new CompanyMembership(user.Id, role, current.UserId));
        audit.Record("member.role_granted", "User", user.Id.ToString(), role.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> RevokeAsync(Guid userId, string role, CancellationToken ct)
    {
        if (!Enum.TryParse<CompanyRole>(role, ignoreCase: true, out var r)) return Error.Validation("role", "Unknown role.");

        var membership = await db.CompanyMemberships.FirstOrDefaultAsync(m => m.UserId == userId && m.Role == r, ct);
        if (membership is null) return Error.NotFound("That member does not hold that role here.");

        if (r == CompanyRole.Administrator &&
            await db.CompanyMemberships.CountAsync(m => m.Role == CompanyRole.Administrator, ct) == 1)
            return Error.Conflict("The company must keep at least one administrator.");

        db.CompanyMemberships.Remove(membership);
        audit.Record("member.role_revoked", "User", userId.ToString(), r.ToString());
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<IReadOnlyList<AuditEntryDto>> RecentActivityAsync(int? take, CancellationToken ct)
    {
        var rows = await db.AuditEntries.AsNoTracking()
            .Where(a => !a.Action.StartsWith(AuditLog.AccountActions))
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
