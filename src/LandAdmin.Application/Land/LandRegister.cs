using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>The lands a ministry or estate holds, and the allotments made from them.</summary>
public sealed class LandRegister(IApplicationDbContext db, ITenantContext tenant, IIdentityService identity, PlotSizes plotSizes, ICurrentUser current,
    AuditLog audit, TimeProvider clock)
{
    public const int MaxSetOutAtOnce = 1000;

    public async Task<IReadOnlyList<LandDto>> ListAsync(CancellationToken ct) =>
        await ToDtosAsync(db.LandUnits.Where(l => l.Kind == LandKind.WholeLand), ct);

    public async Task<Result<LandDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var land = (await ToDtosAsync(db.LandUnits.Where(l => l.Id == id), ct)).SingleOrDefault();
        if (land is null) return NoLand();

        var allotments = await ToDtosAsync(db.LandUnits.Where(l => l.ParentId == id), ct);
        var surveys = await db.BoundarySurveys.AsNoTracking().Where(s => s.LandUnitId == id).OrderByDescending(s => s.CreatedAt)
            .Select(s => new { s.Id, s.Method, s.Grade, s.Status, s.SquareMetres, s.AreaUncertainty, s.CreatedAt, s.CapturedByUserId }).ToListAsync(ct);
        var names = (await identity.FindManyAsync(surveys.Select(s => s.CapturedByUserId).Distinct().ToList(), ct)).ToDictionary(u => u.Id, u => u.FullName);

        var plans = await db.PaperPlans.AsNoTracking().Where(p => p.LandUnitId == id).OrderByDescending(p => p.CreatedAt)
            .Select(p => new { p.Id, p.PlanNumber, p.SurveyorName, p.SurveyedOn, p.AdoptedAt, p.Method, p.SquareMetres, p.CreatedAt }).ToListAsync(ct);

        var used = allotments.Sum(SizeOf);
        return new LandDetailDto(land, allotments,
            surveys.Select(s => new SurveySummaryDto(s.Id, s.Method.ToString(), s.Grade.ToString(), s.Status.ToString(), s.SquareMetres,
                s.AreaUncertainty, s.CreatedAt, names.GetValueOrDefault(s.CapturedByUserId))).ToList(),
            used, land.Kind == nameof(LandKind.WholeLand) && SizeOf(land) is > 0 and var size ? size - used : null,
            plans.Select(p => new PlanSummaryDto(p.Id, p.PlanNumber, p.SurveyorName, p.SurveyedOn,
                PaperPlans.StatusOf(p.AdoptedAt is not null, p.Method is not null), p.SquareMetres, p.CreatedAt)).ToList());
    }

    /// <summary>The best known size: as measured, or from its paper plan, or else as promised or stated. Zero when unknown.</summary>
    internal static double SizeOf(LandDto l) =>
        l.SurveyedSquareMetres ?? l.PlanSquareMetres ?? l.AllottedSquareMetres ?? l.StatedSquareMetres ?? 0;

    public async Task<Result<LandDto>> AddWholeLandAsync(CreateLandRequest req, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Error.BadRequest($"This call needs the {TenantHeader.Name} header.");
        if (await ReferenceProblemAsync(req.Reference, req.Name, ct) is { } problem) return problem;
        double? stated = null;
        if (req.StatedSize is not null && !LandSizes.TryToSquareMetres(req.StatedSize, out stated))
            return Error.Validation("statedSize", "Give the size in acres, hectares or square metres.");

        var land = LandUnit.Whole(tenantId, req.Reference, req.Name ?? "", stated);
        db.LandUnits.Add(land);
        audit.Record("land.added", "Land", land.Id.ToString(), land.Reference);
        await db.SaveChangesAsync(ct);
        return (await ToDtosAsync(db.LandUnits.Where(l => l.Id == land.Id), ct))[0];
    }

    public async Task<Result<LandDto>> AllotAsync(Guid parentId, CreateAllotmentRequest req, CancellationToken ct)
    {
        var parent = await db.LandUnits.FirstOrDefaultAsync(l => l.Id == parentId, ct);
        if (parent is null) return NoLand();
        if (parent.Kind != LandKind.WholeLand) return Error.Validation("parent", "An allotment can't be split again.");
        if (await ReferenceProblemAsync(req.Reference, req.Name, ct) is { } problem) return problem;
        if (await PlanPieceAsync(req.Size, req.PlotSizeId, req.Use, ct) is var piece && piece.Error is { } wrong) return wrong;
        if (req.Block.Clean() is { Length: > 20 }) return Error.Validation("block", "The block can be up to 20 characters.");

        var (unit, plot, use) = piece.Value;
        var allotment = parent.Allot(req.Reference, req.Name ?? "", req.Size.Quantity, unit, plot, use, req.Block.Clean());
        if (await RoomProblemAsync(parent, allotment.AllottedSquareMetres!.Value, "This allotment needs", ct) is { } noRoom) return noRoom;

        db.LandUnits.Add(allotment);
        audit.Record("land.allotted", "Land", allotment.Id.ToString(), $"{allotment.Reference} from {parent.Reference}: {Describe(req.Size.Quantity, unit, plot)}");
        if (await SaveAsync(ct) is { } clash) return clash;
        return (await ToDtosAsync(db.LandUnits.Where(l => l.Id == allotment.Id), ct))[0];
    }

    /// <summary>Sets out a block of equal, numbered pieces in one go.</summary>
    public async Task<Result<IReadOnlyList<LandDto>>> SetOutAsync(Guid parentId, SetOutLayoutRequest req, CancellationToken ct)
    {
        var parent = await db.LandUnits.FirstOrDefaultAsync(l => l.Id == parentId, ct);
        if (parent is null) return NoLand();
        if (parent.Kind != LandKind.WholeLand) return Error.Validation("parent", "An allotment can't be split again.");
        if (req.Block.Clean() is not { Length: <= 20 } block) return Error.Validation("block", "Name the block in up to 20 characters, such as A.");
        if (req.Count is not (>= 1 and <= MaxSetOutAtOnce)) return Error.Validation("count", $"Set out 1 to {MaxSetOutAtOnce:#,0} pieces at a time.");
        if (req.FirstNumber is not (>= 1 and <= 99_999)) return Error.Validation("firstNumber", "The first number must be between 1 and 99,999.");
        if (await PlanPieceAsync(req.Size, req.PlotSizeId, req.Use, ct) is var piece && piece.Error is { } wrong) return wrong;

        var references = Enumerable.Range(req.FirstNumber, req.Count).Select(n => $"{parent.Reference}-{block}-{n:000}").ToList();
        if (references[^1].Length > 60) return Error.Validation("block", "The land's reference and the block together are too long. Use a shorter block name.");
        var taken = await db.LandUnits.Where(l => references.Contains(l.Reference)).OrderBy(l => l.Reference).Select(l => l.Reference).FirstOrDefaultAsync(ct);
        if (taken is not null) return Error.Conflict($"{taken} is already used here. Start from a higher number.");

        var (unit, plot, use) = piece.Value;
        var pieces = references.Select(r => parent.Allot(r, "", req.Size.Quantity, unit, plot, use, block)).ToList();
        if (await RoomProblemAsync(parent, pieces.Sum(p => p.AllottedSquareMetres!.Value), "This layout needs", ct) is { } noRoom) return noRoom;

        db.LandUnits.AddRange(pieces);
        audit.Record("land.set_out", "Land", parent.Id.ToString(), $"{req.Count:#,0} pieces, {references[0]} to {references[^1]}: {Describe(req.Size.Quantity, unit, plot)} each");
        if (await SaveAsync(ct) is { } clash) return clash;
        return new Result<IReadOnlyList<LandDto>>(await ToDtosAsync(db.LandUnits.Where(l => references.Contains(l.Reference)), ct), null);
    }

    /// <summary>Takes back a piece of land that was set out by mistake. Anything with a history stays.</summary>
    public async Task<Result> RemoveAsync(Guid id, CancellationToken ct)
    {
        var land = await db.LandUnits.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (land is null) return NoLand();
        if (await db.LandUnits.AnyAsync(l => l.ParentId == id, ct)) return Error.Conflict($"{land.Reference} has allotments in it.");
        if (await db.Allocations.AnyAsync(a => a.Parcels.Any(p => p.LandUnitId == id), ct)) return Error.Conflict($"{land.Reference} has been allocated before, so its record must stay.");
        if (await db.BoundarySurveys.AnyAsync(s => s.LandUnitId == id, ct) || await db.PaperPlans.AnyAsync(p => p.LandUnitId == id, ct))
            return Error.Conflict($"{land.Reference} has a survey or a paper plan, so its record must stay.");

        if (land.ParentId is { } parentId) (await db.LandUnits.SingleAsync(l => l.Id == parentId, ct)).Touch();
        db.LandUnits.Remove(land);
        audit.Record("land.removed", "Land", land.Id.ToString(), land.Reference);
        return await SaveAsync(ct) is { } clash ? clash : Result.Ok();
    }

    internal static Error NoLand() => Error.NotFound("No such land here.");

    private static string Describe(double quantity, AreaUnit unit, PlotSize plot) =>
        $"{quantity:0.####} {unit}{(unit == AreaUnit.Plot ? $" of {plot.Name}" : "")}";

    internal async Task<Result<(AreaUnit Unit, PlotSize Plot, LandUse? Use)>> PlanPieceAsync(LandSizeDto? size, Guid? plotSizeId, string? use, CancellationToken ct)
    {
        if (!LandSizes.TryParse(size, out var unit)) return Error.Validation("size", "Give a size of more than zero in plots, acres, hectares or square metres.");
        if (!TryUse(use, out var parsed)) return UnknownUse();
        var here = await plotSizes.CurrentAsync(ct);
        var plot = here.PlotSizes.FirstOrDefault(p => p.Id == (plotSizeId ?? here.StandardPlotSizeId));
        if (plot is null) return Error.Validation("plotSizeId", "That plot size is no longer offered here. Refresh and choose again.");
        return (unit, plot, parsed);
    }

    internal static bool TryUse(string? text, out LandUse? use)
    {
        use = null;
        if (text.Clean() is not { } given) return true;
        if (!Enum.TryParse<LandUse>(given, ignoreCase: true, out var known) || !Enum.IsDefined(known)) return false;
        use = known;
        return true;
    }

    internal static Error UnknownUse() => Error.Validation("use", $"Choose one of these uses: {string.Join(", ", Enum.GetNames<LandUse>())}.");

    /// <summary>Whether the whole land still has room. Nothing to check while its size is unknown.</summary>
    internal async Task<Error?> RoomProblemAsync(LandUnit parent, double needed, string what, CancellationToken ct) =>
        (await GetAsync(parent.Id, ct)).Value!.RemainingSquareMetres is { } left && needed > left + 0.01
            ? Error.Conflict($"Only {Math.Max(0, left):#,0} m² of {parent.Reference} is left. {what} {needed:#,0} m².")
            : null;

    internal async Task<Error?> SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed this land just now. Refresh and try again.");
        }
    }

    private async Task<Error?> ReferenceProblemAsync(string? reference, string? name, CancellationToken ct)
    {
        reference = reference?.Trim();
        if (string.IsNullOrEmpty(reference) || reference.Length > 60) return Error.Validation("reference", "Give a reference of up to 60 characters.");
        if (name?.Trim().Length > 200) return Error.Validation("name", "The name can be up to 200 characters.");
        return await db.LandUnits.AnyAsync(l => l.Reference == reference, ct) ? Error.Conflict($"{reference} is already used here.") : null;
    }

    internal async Task<IReadOnlyList<LandDto>> ToDtosAsync(IQueryable<LandUnit> lands, CancellationToken ct)
    {
        var standard = (await plotSizes.CurrentAsync(ct)).StandardPlotSize;
        var rows = await lands.AsNoTracking().OrderBy(l => l.Reference).Select(l => new
        {
            Land = l,
            Surveyed = db.BoundarySurveys.Where(s => s.Id == l.SignedSurveyId).Select(s => (double?)s.SquareMetres).FirstOrDefault(),
            Plan = db.PaperPlans.Where(p => p.Id == l.AdoptedPlanId).Select(p => p.SquareMetres).FirstOrDefault(),
            Holder = db.Allocations.Where(a => a.Id == l.AllocationId)
                .Select(a => new
                {
                    a.Status, a.Price, a.FirstPayment, a.Months, a.AgreedOn,
                    Paid = db.Payments.Where(p => p.AllocationId == a.Id && p.VoidedAt == null).Sum(p => p.Amount),
                    Name = db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => s.Name).First(),
                }).FirstOrDefault(),
            Allotments = db.LandUnits.Count(a => a.ParentId == l.Id),
        }).ToListAsync(ct);
        // Survey staff see who holds a piece, but not how it is paid for.
        var seesMoney = current.HasAnyRole(TenantRole.EstateManager, TenantRole.Administrator, TenantRole.Approver);
        var today = clock.Today();
        return rows.Select(r => new LandDto(r.Land.Id, r.Land.ParentId, r.Land.Kind.ToString(), r.Land.Reference, r.Land.Name,
            r.Land.PlotSizeName ?? standard.Name, r.Land.PlotSquareMetres ?? standard.SquareMetres,
            r.Land.Quantity is { } q ? new LandSizeDto(q, r.Land.Basis.ToString()!) : null,
            r.Land.AllottedSquareMetres, r.Surveyed, r.Land.SignedSurveyId, r.Allotments,
            r.Land.Use?.ToString(), r.Land.Block, r.Land.StatedSquareMetres, r.Plan, r.Land.AdoptedPlanId,
            r.Land.Kind == LandKind.WholeLand ? null : AvailabilityOf(r.Land.Use, r.Holder?.Status), r.Land.AllocationId, r.Holder?.Name,
            seesMoney && r.Holder is { } h ? new PaymentSchedule(h.Price, h.FirstPayment, h.Months, h.AgreedOn).Standing(h.Paid, today).ToString() : null, EstateMaps.LabelOf(r.Land))).ToList();
    }

    private static string AvailabilityOf(LandUse? use, AllocationStatus? held) =>
        held?.ToString() ?? (use == LandUse.Reserved ? "Kept" : "Available");
}
