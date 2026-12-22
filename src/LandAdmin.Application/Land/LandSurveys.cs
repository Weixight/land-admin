using LandAdmin.Application.Audit;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>
/// Takes in boundaries measured in the field, works out their figures and grade itself (the phone's are only a
/// preview), and records a surveyor's sign-off.
/// </summary>
public sealed class LandSurveys(
    IApplicationDbContext db, ITenantContext tenant, ICurrentUser current, IIdentityService identity,
    BoundaryChecks checks, AuditLog audit, TimeProvider clock)
{
    private const int MaxPoints = 500;
    private const double MaxSpanDegrees = 0.5;

    public async Task<Result<SurveyDto>> SubmitAsync(Guid landId, SubmitSurveyRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId || tenant.TenantId is not { } tenantId) return Error.Unauthorized();
        var land = await db.LandUnits.AsNoTracking().FirstOrDefaultAsync(l => l.Id == landId, ct);
        if (land is null) return LandRegister.NoLand();
        if (req.Id == Guid.Empty) return Error.Validation("id", "The survey needs an id.");

        var stored = await db.BoundarySurveys.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.Id, ct);
        if (stored is not null)
            return stored.LandUnitId == landId && stored.CapturedByUserId == userId ? await ToDtoAsync(stored, land, ct) : Error.Conflict("That survey id is already used.");

        if (!TryParse<SurveyMethod>(req.Method, out var method)) return Error.Validation("method", "Unknown survey method.");
        if (req.Receiver?.Length > 120 || req.CorrectionSource?.Length > 200) return Error.Validation("receiver", "The receiver or correction source name is too long.");
        if (req.AntennaHeight is { } h && h is not (>= 0 and <= 10)) return Error.Validation("antennaHeight", "The antenna height must be between 0 and 10 metres.");
        if (req.Points is not { Count: >= 3 and <= MaxPoints }) return Error.Validation("points", $"A boundary needs 3 to {MaxPoints} beacons.");

        var points = new List<SurveyPoint>();
        foreach (var p in req.Points)
        {
            if (ToPoint(p, points.Count + 1) is not { } point) return Error.Validation("points", $"Beacon {points.Count + 1} has a reading that can't be right.");
            points.Add(point);
        }
        SurveyPoint? closing = null;
        if (req.ClosingCheck is not null && (closing = ToPoint(req.ClosingCheck, 0)) is null)
            return Error.Validation("closingCheck", "The closing check has a reading that can't be right.");

        if (points.Max(p => p.Latitude) - points.Min(p => p.Latitude) > MaxSpanDegrees ||
            points.Max(p => p.Longitude) - points.Min(p => p.Longitude) > MaxSpanDegrees)
            return Error.Validation("points", "The beacons are too far apart to be one piece of land.");
        if (!BoundaryChecks.IsSimple(points.Select(p => p.Position).ToList()))
            return Error.Validation("points", "The boundary crosses itself. Capture the beacons in order around the land.");

        var survey = new BoundarySurvey(req.Id, tenantId, landId, userId, method, Clean(req.Receiver), Clean(req.CorrectionSource), req.AntennaHeight, points, closing);
        if (survey.SquareMetres < 1) return Error.Validation("points", "The beacons don't enclose any land.");

        db.BoundarySurveys.Add(survey);
        audit.Record("survey.submitted", "Survey", survey.Id.ToString(), $"{land.Reference}: {survey.SquareMetres:#,0.0} m², {survey.Grade}");
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(survey, land, ct);
    }

    public async Task<Result<SurveyDto>> GetAsync(Guid id, CancellationToken ct) =>
        await FindAsync(id, ct) is var (survey, land) ? await ToDtoAsync(survey, land, ct) : NoSurvey();

    /// <summary>
    /// A surveyor vouches for a title-grade survey, which then sets the land's boundary. The name and licence are
    /// recorded as stated: checking them against the register of surveyors is not built yet.
    /// </summary>
    public async Task<Result<SurveyDto>> SignAsync(Guid id, SignSurveyRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (await FindAsync(id, ct) is not var (survey, land)) return NoSurvey();
        var (name, licence) = (Clean(req.SurveyorName), Clean(req.Licence));
        if (name is null || name.Length > 200) return Error.Validation("surveyorName", "Give the surveyor's full name.");
        if (licence is null || licence.Length > 60) return Error.Validation("licence", "Give the surveyor's licence number.");
        if (!req.BeaconsConfirmed) return Error.Validation("beaconsConfirmed", "Confirm that the points match the beacons on the ground.");
        if (req.Remarks?.Length > 1000) return Error.Validation("remarks", "Remarks can be up to 1,000 characters.");
        if (survey.Status != SurveyStatus.Submitted) return Error.Conflict("This survey has already been signed or returned.");
        if (survey.Grade != SurveyGrade.TitleGrade) return Error.Conflict("Only a title-grade survey can be signed. " + TitleGradeRules.Shortfalls(survey)[0]);

        // Marks the whole land as changed before checking, so signing two clashing allotments at once collides on save.
        if (land.ParentId is { } parentId) (await db.LandUnits.SingleAsync(l => l.Id == parentId, ct)).Touch();
        var conflicts = await checks.ConflictsAsync(survey, land, ct);
        if (conflicts.Count > 0) return Error.Conflict(string.Join(" ", conflicts));

        if (land.SignedSurveyId is { } oldId) (await db.BoundarySurveys.SingleAsync(s => s.Id == oldId, ct)).Supersede();
        survey.Sign(userId, name, licence, Clean(req.Remarks), clock.GetUtcNow());
        land.AdoptBoundary(survey);
        audit.Record("survey.signed", "Survey", survey.Id.ToString(), $"{land.Reference}: {survey.SquareMetres:#,0.0} m² by {name}, licence {licence}");
        return await SaveAsync(survey, land, ct);
    }

    public async Task<Result<SurveyDto>> ReturnAsync(Guid id, ReturnSurveyRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        if (await FindAsync(id, ct) is not var (survey, land)) return NoSurvey();
        if (Clean(req.Remarks) is not { Length: <= 1000 } remarks) return Error.Validation("remarks", "Say what needs to be done again, in up to 1,000 characters.");
        if (survey.Status != SurveyStatus.Submitted) return Error.Conflict("This survey has already been signed or returned.");

        survey.Return(userId, remarks, clock.GetUtcNow());
        audit.Record("survey.returned", "Survey", survey.Id.ToString(), $"{land.Reference}: {remarks}");
        return await SaveAsync(survey, land, ct);
    }

    private async Task<Result<SurveyDto>> SaveAsync(BoundarySurvey survey, LandUnit land, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed this land just now. Refresh and try again.");
        }
        return await ToDtoAsync(survey, land, ct);
    }

    private static Error NoSurvey() => Error.NotFound("No such survey here.");
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static bool TryParse<T>(string? s, out T value) where T : struct, Enum => Enum.TryParse(s, ignoreCase: true, out value) && Enum.IsDefined(value);

    private async Task<(BoundarySurvey, LandUnit)?> FindAsync(Guid id, CancellationToken ct)
    {
        var survey = await db.BoundarySurveys.FirstOrDefaultAsync(s => s.Id == id, ct);
        return survey is null ? null : (survey, await db.LandUnits.SingleAsync(l => l.Id == survey.LandUnitId, ct));
    }

    private static SurveyPoint? ToPoint(SurveyPointDto? p, int sequence)
    {
        if (p is null || !TryParse<FixQuality>(p.Fix, out var fix) || fix == FixQuality.None) return null;
        if (p.Latitude is not (>= -80 and <= 84) || p.Longitude is not (>= -180 and <= 180)) return null;
        if (p.HorizontalAccuracy is not (> 0 and <= 1000) || p.Readings < 1 || p.Satellites < 0) return null;
        if (p.EllipsoidHeight is { } h && h is not (>= -500 and <= 9000)) return null;
        if (p.Hdop is { } d && d is not (>= 0 and <= 100)) return null;
        if (p.CorrectionAge is { } a && a is not (>= 0 and <= 86_400)) return null;
        if (Clean(p.Label) is { Length: > 20 }) return null;
        return new SurveyPoint
        {
            Sequence = sequence,
            Label = Clean(p.Label) ?? $"B{sequence}",
            Latitude = p.Latitude,
            Longitude = p.Longitude,
            EllipsoidHeight = p.EllipsoidHeight,
            HorizontalAccuracy = p.HorizontalAccuracy,
            Fix = fix,
            Satellites = p.Satellites,
            Hdop = p.Hdop,
            CorrectionAge = p.CorrectionAge,
            Readings = p.Readings,
            ObservedAt = p.ObservedAt,
        };
    }

    private async Task<SurveyDto> ToDtoAsync(BoundarySurvey s, LandUnit land, CancellationToken ct)
    {
        var points = s.Points.OrderBy(p => p.Sequence).ToList();
        var zone = Utm.ZoneOf(points[0].Longitude);
        var sides = new BoundaryFigure(points.Select(p => p.Position).ToList()).Sides();
        var conflicts = s.Status == SurveyStatus.Submitted ? await checks.ConflictsAsync(s, land, ct) : [];
        var captured = (await identity.FindManyAsync([s.CapturedByUserId], ct)).FirstOrDefault();

        return new SurveyDto(s.Id, land.Id, land.Reference, s.Method.ToString(), s.Grade.ToString(), s.Status.ToString(), s.Receiver, s.CorrectionSource,
            s.AntennaHeight, s.SquareMetres, s.AreaUncertainty, s.PerimeterMetres, s.Misclosure, $"{zone}{(points[0].Latitude >= 0 ? 'N' : 'S')}",
            points.Select(p =>
            {
                var utm = Utm.Project(p.Position, zone);
                return new SurveyCoordinateDto(new SurveyPointDto(p.Label, p.Latitude, p.Longitude, p.EllipsoidHeight, p.HorizontalAccuracy, p.Fix.ToString(),
                    p.Satellites, p.Hdop, p.CorrectionAge, p.Readings, p.ObservedAt), utm.Easting, utm.Northing);
            }).ToList(),
            sides.Select(x => new SurveySideDto(points[x.From].Label, points[x.To].Label, x.Metres, x.GridBearing)).ToList(),
            TitleGradeRules.Shortfalls(s), conflicts, s.CreatedAt, captured?.FullName, s.SurveyorName, s.SurveyorLicence, s.DecidedAt, s.Remarks);
    }
}
