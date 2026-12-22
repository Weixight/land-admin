using LandAdmin.Application.Audit;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>The lands a ministry or estate holds, and the allotments made from them.</summary>
public sealed class LandRegister(IApplicationDbContext db, ITenantContext tenant, IIdentityService identity, AuditLog audit)
{
    private const string BadPlotSize = "A plot must be between 50 and 100,000 square metres.";

    public async Task<SurveySettingsDto> SettingsAsync(CancellationToken ct) =>
        new(await db.Tenants.Where(t => t.Id == tenant.TenantId).Select(t => t.PlotSquareMetres).SingleAsync(ct));

    public async Task<Result<SurveySettingsDto>> SetPlotSizeAsync(SurveySettingsDto req, CancellationToken ct)
    {
        if (!LandArea.IsValidPlotSize(req.PlotSquareMetres)) return Error.Validation("plotSquareMetres", BadPlotSize);
        var t = await db.Tenants.SingleAsync(x => x.Id == tenant.TenantId, ct);
        audit.Record("settings.plot_size_changed", "Tenant", t.Id.ToString(), $"{t.PlotSquareMetres:0.##} m² to {req.PlotSquareMetres:0.##} m²");
        t.SetPlotSize(req.PlotSquareMetres);
        await db.SaveChangesAsync(ct);
        return new SurveySettingsDto(t.PlotSquareMetres);
    }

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

        // An allotment takes what was measured once signed, and what was promised until then.
        var used = allotments.Sum(a => a.SurveyedSquareMetres ?? a.AllottedSquareMetres ?? 0);
        return new LandDetailDto(land, allotments,
            surveys.Select(s => new SurveySummaryDto(s.Id, s.Method.ToString(), s.Grade.ToString(), s.Status.ToString(), s.SquareMetres,
                s.AreaUncertainty, s.CreatedAt, names.GetValueOrDefault(s.CapturedByUserId))).ToList(),
            used, land.Kind == nameof(LandKind.WholeLand) ? land.SurveyedSquareMetres - used : null);
    }

    public async Task<Result<LandDto>> AddWholeLandAsync(CreateLandRequest req, CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Error.BadRequest($"This call needs the {TenantHeader.Name} header.");
        if (await ReferenceProblemAsync(req.Reference, req.Name, ct) is { } problem) return problem;
        var plot = req.PlotSquareMetres ?? (await SettingsAsync(ct)).PlotSquareMetres;
        if (!LandArea.IsValidPlotSize(plot)) return Error.Validation("plotSquareMetres", BadPlotSize);

        var land = LandUnit.Whole(tenantId, req.Reference, req.Name ?? "", plot);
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
        if (!Enum.TryParse<AreaUnit>(req.Size?.Unit, ignoreCase: true, out var unit) || !Enum.IsDefined(unit))
            return Error.Validation("size", "Choose plot, acre, hectare or square metre.");
        if (!double.IsFinite(req.Size!.Quantity) || req.Size.Quantity <= 0)
            return Error.Validation("size", "The size must be more than zero.");

        var allotment = parent.Allot(req.Reference, req.Name ?? "", req.Size.Quantity, unit);
        var detail = (await GetAsync(parentId, ct)).Value!;
        if (detail.RemainingSquareMetres is { } left && allotment.AllottedSquareMetres > left + 0.01)
            return Error.Conflict($"Only {Math.Max(0, left):#,0} m² of {parent.Reference} is left. This allotment needs {allotment.AllottedSquareMetres:#,0} m².");

        db.LandUnits.Add(allotment);
        audit.Record("land.allotted", "Land", allotment.Id.ToString(), $"{allotment.Reference} from {parent.Reference}: {req.Size.Quantity:0.####} {unit}");
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed this land just now. Refresh and try again.");
        }
        return (await ToDtosAsync(db.LandUnits.Where(l => l.Id == allotment.Id), ct))[0];
    }

    internal static Error NoLand() => Error.NotFound("No such land here.");

    private async Task<Error?> ReferenceProblemAsync(string? reference, string? name, CancellationToken ct)
    {
        reference = reference?.Trim();
        if (string.IsNullOrEmpty(reference) || reference.Length > 60) return Error.Validation("reference", "Give a reference of up to 60 characters.");
        if (name?.Trim().Length > 200) return Error.Validation("name", "The name can be up to 200 characters.");
        return await db.LandUnits.AnyAsync(l => l.Reference == reference, ct) ? Error.Conflict($"{reference} is already used here.") : null;
    }

    private async Task<IReadOnlyList<LandDto>> ToDtosAsync(IQueryable<LandUnit> lands, CancellationToken ct)
    {
        var rows = await lands.AsNoTracking().OrderBy(l => l.Reference).Select(l => new
        {
            Land = l,
            Surveyed = db.BoundarySurveys.Where(s => s.Id == l.SignedSurveyId).Select(s => (double?)s.SquareMetres).FirstOrDefault(),
            Allotments = db.LandUnits.Count(a => a.ParentId == l.Id),
        }).ToListAsync(ct);
        return rows.Select(r => new LandDto(r.Land.Id, r.Land.ParentId, r.Land.Kind.ToString(), r.Land.Reference, r.Land.Name, r.Land.PlotSquareMetres,
            r.Land.Quantity is { } q ? new LandSizeDto(q, r.Land.Basis.ToString()!) : null,
            r.Land.AllottedSquareMetres, r.Surveyed, r.Land.SignedSurveyId, r.Allotments)).ToList();
    }
}
