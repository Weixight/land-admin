using System.Text.Json;
using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Application.Files;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>Brings existing paper survey plans into the app: import the scan, read the boundary from it, correct it, adopt it.</summary>
public sealed class PaperPlans(
    IApplicationDbContext db, ITenantContext tenant, ICurrentUser current, IIdentityService identity,
    FileStore files, BoundaryChecks checks, AuditLog audit, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static string StatusOf(bool adopted, bool digitized) => adopted ? "Adopted" : digitized ? "Digitized" : "Imported";

    public async Task<Result<PlanDto>> ImportAsync(Guid landId, ImportPlanRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId || tenant.TenantId is not { } tenantId) return Error.Unauthorized();
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (land is null) return LandRegister.NoLand();
        if (!await files.CanAttachAsync(req.FileId, ct)) return Error.Validation("fileId", "Upload the scan of the plan first.");
        if (await db.PaperPlans.AnyAsync(p => p.FileId == req.FileId, ct)) return Error.Conflict("That scan is already imported.");
        if (ToTitle(req.Title) is var title && title.Error is { } wrong) return wrong;

        var plan = new PaperPlan(tenantId, landId, req.FileId, userId, title.Value!);
        db.PaperPlans.Add(plan);
        audit.Record("plan.imported", "Plan", plan.Id.ToString(), $"{land.Reference}{(plan.PlanNumber is { } n ? $": {n}" : "")}");
        return await SaveAsync(plan, land, ct);
    }

    public async Task<Result<PlanDto>> GetAsync(Guid id, CancellationToken ct) =>
        await FindAsync(id, ct) is var (plan, land) ? await ToDtoAsync(plan, land, ct) : NoPlan();

    public async Task<Result<FileContent>> FileAsync(Guid id, CancellationToken ct) =>
        await db.PaperPlans.Where(p => p.Id == id).Select(p => (Guid?)p.FileId).FirstOrDefaultAsync(ct) is { } fileId ? await files.ReadAsync(fileId, ct) : NoPlan();

    public async Task<Result<PlanDto>> DescribeAsync(Guid id, PlanTitleDto req, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not var (plan, land)) return NoPlan();
        if (plan.IsAdopted) return MustReopen();
        if (ToTitle(req) is var title && title.Error is { } wrong) return wrong;
        plan.Describe(title.Value!);
        audit.Record("plan.described", "Plan", plan.Id.ToString(), $"{land.Reference}: {plan.PlanNumber}");
        return await SaveAsync(plan, land, ct);
    }

    /// <summary>Works out the boundary and keeps the entry as it was typed. Send it again to correct it.</summary>
    public async Task<Result<PlanDto>> DigitizeAsync(Guid id, DigitizePlanRequest req, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not var (plan, land)) return NoPlan();
        if (plan.IsAdopted) return MustReopen();
        if (PlanDigitizer.Read(req) is var read && read.Error is { } wrong) return wrong;

        plan.Digitize(read.Value!, JsonSerializer.Serialize(req, Json));
        audit.Record("plan.digitized", "Plan", plan.Id.ToString(), $"{land.Reference}: {plan.SquareMetres:#,0.0} m² by {plan.Method}");
        return await SaveAsync(plan, land, ct);
    }

    /// <summary>Works out the boundary without keeping it, so that corners can be moved and checked as they are entered.</summary>
    public async Task<Result<PlanDto>> PreviewAsync(Guid id, DigitizePlanRequest req, CancellationToken ct)
    {
        var plan = await db.PaperPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plan is null) return NoPlan();
        if (plan.IsAdopted) return MustReopen();
        if (PlanDigitizer.Read(req) is var read && read.Error is { } wrong) return wrong;
        plan.Digitize(read.Value!, JsonSerializer.Serialize(req, Json));
        return await ToDtoAsync(plan, await db.LandUnits.AsNoTracking().SingleAsync(l => l.Id == plan.LandUnitId, ct), ct);
    }

    /// <summary>Makes the digitized plan the land's boundary, in place of any plan adopted before. A signed survey still counts first.</summary>
    public async Task<Result<PlanDto>> AdoptAsync(Guid id, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (await FindAsync(id, ct) is not var (plan, land)) return NoPlan();
        if (plan.IsAdopted) return Error.Conflict("This plan is already adopted.");
        if (PlanRules.Blocker(plan) is { } reason) return Error.Conflict(reason);

        // Marks the whole land as changed before checking, so adopting two clashing plans at once collides on save.
        if (land.ParentId is { } parentId) (await db.LandUnits.SingleAsync(l => l.Id == parentId, ct)).Touch();
        var conflicts = await checks.ConflictsAsync(plan, land, ct);
        if (conflicts.Count > 0) return Error.Conflict(string.Join(" ", conflicts));

        if (land.AdoptedPlanId is { } oldId) (await db.PaperPlans.SingleAsync(p => p.Id == oldId, ct)).Reopen();
        plan.Adopt(userId, clock.GetUtcNow());
        land.AdoptPlan(plan);
        audit.Record("plan.adopted", "Plan", plan.Id.ToString(), $"{land.Reference}: {plan.SquareMetres:#,0.0} m²");
        return await SaveAsync(plan, land, ct);
    }

    public async Task<Result<PlanDto>> ReopenAsync(Guid id, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not var (plan, land)) return NoPlan();
        if (!plan.IsAdopted) return Error.Conflict("This plan is not adopted.");
        plan.Reopen();
        land.DropPlan();
        audit.Record("plan.reopened", "Plan", plan.Id.ToString(), land.Reference);
        return await SaveAsync(plan, land, ct);
    }

    /// <summary>For a scan imported by mistake.</summary>
    public async Task<Result> RemoveAsync(Guid id, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not var (plan, land)) return NoPlan();
        if (plan.IsAdopted) return MustReopen();
        db.PaperPlans.Remove(plan);
        db.StoredFiles.Remove(await db.StoredFiles.SingleAsync(f => f.Id == plan.FileId, ct));
        audit.Record("plan.removed", "Plan", plan.Id.ToString(), $"{land.Reference}: {plan.PlanNumber}");
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Clash();
        }
        return Result.Ok();
    }

    private static Error NoPlan() => Error.NotFound("No such plan here.");
    private static Error MustReopen() => Error.Conflict("This plan sets the land's boundary. Reopen it before changing it.");
    private static Error Clash() => Error.Conflict("Someone else changed this plan or its land just now. Refresh and try again.");

    private Result<PlanTitle> ToTitle(PlanTitleDto? t)
    {
        if (t is null) return new PlanTitle(null, null, null, null);
        var (number, surveyor) = (t.PlanNumber.Clean(), t.SurveyorName.Clean());
        if (number?.Length > 80) return Error.Validation("planNumber", "The plan number can be up to 80 characters.");
        if (surveyor?.Length > 200) return Error.Validation("surveyorName", "The surveyor's name can be up to 200 characters.");
        if (t.SurveyedOn > clock.Today()) return Error.Validation("surveyedOn", "The survey date can't be in the future.");
        double? stated = null;
        if (t.StatedArea is not null && !LandSizes.TryToSquareMetres(t.StatedArea, out stated))
            return Error.Validation("statedArea", "Give the plan's area in acres, hectares or square metres.");
        return new PlanTitle(number, surveyor, t.SurveyedOn, stated);
    }

    private async Task<(PaperPlan, LandUnit)?> FindAsync(Guid id, CancellationToken ct)
    {
        var plan = await db.PaperPlans.FirstOrDefaultAsync(p => p.Id == id, ct);
        return plan is null ? null : (plan, await db.LandUnits.SingleAsync(l => l.Id == plan.LandUnitId, ct));
    }

    private async Task<Result<PlanDto>> SaveAsync(PaperPlan plan, LandUnit land, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Clash();
        }
        return await ToDtoAsync(plan, land, ct);
    }

    private async Task<PlanDto> ToDtoAsync(PaperPlan p, LandUnit land, CancellationToken ct)
    {
        var corners = p.Corners.OrderBy(c => c.Sequence).ToList();
        var zone = p.Grid?.Wgs84Zone();
        var people = (await identity.FindManyAsync(new[] { p.ImportedByUserId, p.AdoptedByUserId ?? p.ImportedByUserId }.Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.FullName);
        return new PlanDto(p.Id, land.Id, land.Reference, StatusOf(p.IsAdopted, p.IsDigitized), await files.DescribeAsync(p.FileId, ct),
            p.PlanNumber, p.SurveyorName, p.SurveyedOn, p.StatedSquareMetres,
            p.Entry is null ? null : JsonSerializer.Deserialize<DigitizePlanRequest>(p.Entry, Json),
            p.SquareMetres, p.PerimeterMetres, p.Misclosure, p.Precision, p.FitError,
            corners.Select(c =>
            {
                GeoPoint? at = zone is { } z ? Utm.Unproject(new UtmPoint(z, true, c.Easting, c.Northing)) : null;
                return new PlanPositionDto(c.Label, c.Easting, c.Northing, at?.Latitude, at?.Longitude);
            }).ToList(),
            corners.Select((c, i) =>
            {
                var next = corners[(i + 1) % corners.Count];
                return new PlanSideDto(c.Label, next.Label, c.Position.DistanceTo(next.Position), PlaneFigure.Bearing(c.Position, next.Position));
            }).ToList(),
            p.IsAdopted ? null : PlanRules.Blocker(p), PlanRules.Warnings(p), p.IsAdopted ? [] : await checks.ConflictsAsync(p, land, ct),
            p.CreatedAt, people.GetValueOrDefault(p.ImportedByUserId), p.AdoptedAt, p.AdoptedByUserId is { } by ? people.GetValueOrDefault(by) : null);
    }
}
