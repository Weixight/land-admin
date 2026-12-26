using LandAdmin.Application.Common.Models;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;

namespace LandAdmin.Application.Land;

/// <summary>Works out a boundary from what was typed or traced from a paper plan.</summary>
public static class PlanDigitizer
{
    private const int MaxCorners = 500;

    public static Result<PlanFigure> Read(DigitizePlanRequest req)
    {
        if (!TryParse<PlanMethod>(req.Method, out var method)) return Error.Validation("method", "Choose coordinates, bearings and distances, or tracing.");
        if (!TryParse<PlanGrid>(req.Grid, out var grid)) return Error.Validation("grid", "Choose the grid that the plan's coordinates are on, or Local.");
        double metresPerUnit;
        switch (req.LengthUnit?.Trim().ToLowerInvariant())
        {
            case null or "" or "metre": metresPerUnit = 1; break;
            case "foot": metresPerUnit = 1 / PlotSize.FeetPerMetre; break;
            default: return Error.Validation("lengthUnit", "Choose metre or foot.");
        }

        var read = method switch
        {
            PlanMethod.Coordinates => FromCoordinates(req, grid, metresPerUnit),
            PlanMethod.BearingsAndDistances => FromTraverse(req, grid, metresPerUnit),
            _ => FromTrace(req, grid, metresPerUnit),
        };
        if (read.Error is { } error) return error;

        var figure = read.Value!;
        var positions = figure.Corners.Select(c => c.Position).ToList();
        if (figure.Corners.Any(c => c.Label.Length > 20)) return Error.Validation("corners", "A beacon's name can be up to 20 characters.");
        if (positions.FirstOrDefault(p => !grid.IsPlausible(p)) is var far && positions.Any(p => !grid.IsPlausible(p)))
            return Error.Validation("corners", $"{far.East:0.00} E, {far.North:0.00} N is outside Nigeria on this grid. Check the grid, and that easting and northing are not swapped.");
        if (!BoundaryChecks.IsSimple(positions)) return Error.Validation("corners", "The boundary crosses itself. Enter the corners in order around the land.");
        if (PlaneFigure.SquareMetres(positions) < 1) return Error.Validation("corners", "The corners don't enclose any land.");
        return figure;
    }

    private static Result<PlanFigure> FromCoordinates(DigitizePlanRequest req, PlanGrid grid, double metresPerUnit)
    {
        if (req.Corners is not { Count: >= 3 and <= MaxCorners } corners) return Error.Validation("corners", $"Enter 3 to {MaxCorners} corners.");
        // Plans often repeat the first corner at the end of the list.
        var list = corners.Count > 3 && corners[0].Easting == corners[^1].Easting && corners[0].Northing == corners[^1].Northing ? corners.Take(corners.Count - 1) : corners;
        var scale = grid == PlanGrid.Local ? metresPerUnit : 1;
        return new PlanFigure(PlanMethod.Coordinates, grid,
            list.Select((c, i) => Corner(i, c.Label, new PlanePoint(c.Easting * scale, c.Northing * scale))).ToList(), null, null, null, []);
    }

    private static Result<PlanFigure> FromTraverse(DigitizePlanRequest req, PlanGrid grid, double metresPerUnit)
    {
        if (req.Traverse?.Legs is not { Count: >= 3 and <= MaxCorners } sides) return Error.Validation("legs", $"Enter 3 to {MaxCorners} sides, including the last one back to the first corner.");
        var t = req.Traverse;
        if (t.StartEasting is null != t.StartNorthing is null) return Error.Validation("start", "Give both the easting and the northing of the first corner.");
        if (t.StartEasting is null && grid != PlanGrid.Local) return Error.Validation("start", "Give the first corner's coordinates, or choose the Local grid.");

        var legs = new List<TraverseLeg>();
        foreach (var side in sides)
        {
            if (Bearings.Parse(side.Bearing) is not { } bearing)
                return Error.Validation("legs", $"Side {legs.Count + 1}: \"{side.Bearing}\" is not a bearing. Write it like 45°30'15\", 45 30 15 or N 45°30' E.");
            if (side.Distance is not (> 0 and < 100_000)) return Error.Validation("legs", $"Side {legs.Count + 1}: the distance must be more than zero.");
            legs.Add(new TraverseLeg(bearing, side.Distance * metresPerUnit));
        }

        var scale = grid == PlanGrid.Local ? metresPerUnit : 1;
        var traverse = new Traverse(new PlanePoint((t.StartEasting ?? 0) * scale, (t.StartNorthing ?? 0) * scale), legs, t.Adjust);
        var corners = traverse.Corners.Select((p, i) => Corner(i, sides[i].From, p)).ToList();
        var notes = new List<string>();
        if (traverse.Precision < PlanRules.GoodPrecision && traverse.SuspectDistances() is { Count: > 0 } suspects)
        {
            var names = suspects.Select(i => $"{corners[i].Label} to {corners[(i + 1) % corners.Count].Label}");
            notes.Add($"One misread distance could explain the closing error. Check {string.Join(", or ", names)}: it may be out by about {traverse.Misclosure:#,0.0} m.");
        }
        return new PlanFigure(PlanMethod.BearingsAndDistances, grid, corners, traverse.Misclosure, traverse.Precision, null, notes);
    }

    private static Result<PlanFigure> FromTrace(DigitizePlanRequest req, PlanGrid grid, double metresPerUnit)
    {
        if (req.Trace?.Corners is not { Count: >= 3 and <= MaxCorners } traced) return Error.Validation("corners", $"Mark 3 to {MaxCorners} corners on the scan.");
        if (!traced.All(p => IsOnScan(p.X, p.Y))) return Error.Validation("corners", "A corner is not on the scan.");

        var notes = new List<string>();
        List<ScanControl> controls;
        if (req.Trace.Controls is { Count: > 0 } given)
        {
            if (given.Count is < 2 or > 50) return Error.Validation("controls", "Mark 2 to 50 places on the scan whose coordinates you can read.");
            if (!given.All(c => IsOnScan(c.X, c.Y))) return Error.Validation("controls", "A control point is not on the scan.");
            var scale = grid == PlanGrid.Local ? metresPerUnit : 1;
            controls = given.Select(c => new ScanControl(c.X, c.Y, new PlanePoint(c.Easting * scale, c.Northing * scale))).ToList();
            if (!controls.All(c => grid.IsPlausible(c.Grid))) return Error.Validation("controls", "A control point is outside Nigeria on this grid. Check the grid, and that easting and northing are not swapped.");
            if (controls.Count == 2) notes.Add("Only two control points were used, so a skewed scan can't be noticed. Add a third if you can.");
        }
        else if (req.Trace.KnownSide is { } side)
        {
            if (grid != PlanGrid.Local) return Error.Validation("grid", "A known side sets the scale but not the place. Use the Local grid, or mark control points.");
            if (!IsOnScan(side.FromX, side.FromY) || !IsOnScan(side.ToX, side.ToY)) return Error.Validation("knownSide", "The known side is not on the scan.");
            if (side.Distance is not (> 0 and < 100_000)) return Error.Validation("knownSide", "The length of the known side must be more than zero.");
            double bearing;
            if (string.IsNullOrWhiteSpace(side.Bearing))
            {
                bearing = PlaneFigure.Bearing(new PlanePoint(side.FromX, -side.FromY), new PlanePoint(side.ToX, -side.ToY));
                notes.Add("No bearing was given, so the top of the scan was taken as north.");
            }
            else if (Bearings.Parse(side.Bearing) is { } stated) bearing = stated;
            else return Error.Validation("knownSide", $"\"{side.Bearing}\" is not a bearing. Write it like 45°30'15\", 45 30 15 or N 45°30' E.");

            var (sin, cos) = Math.SinCos(double.DegreesToRadians(bearing));
            var metres = side.Distance * metresPerUnit;
            controls = [new(side.FromX, side.FromY, default), new(side.ToX, side.ToY, new PlanePoint(metres * sin, metres * cos))];
        }
        else return Error.Validation("controls", "Mark at least two places whose coordinates you can read, or one side whose length you know.");

        ScanFit fit;
        try
        {
            fit = new ScanFit(controls);
        }
        catch (ArgumentException)
        {
            return Error.Validation("controls", "The places marked to set the scale must be apart from each other.");
        }
        return new PlanFigure(PlanMethod.Traced, grid, traced.Select((p, i) => Corner(i, p.Label, fit.ToGrid(p.X, p.Y))).ToList(), null, null,
            controls.Count > 2 ? fit.ErrorMetres : null, notes);
    }

    private static PlanCorner Corner(int index, string? label, PlanePoint at) =>
        new(index + 1, string.IsNullOrWhiteSpace(label) ? $"B{index + 1}" : label.Trim(), at.East, at.North);

    private static bool IsOnScan(double x, double y) => x is >= 0 and <= 100_000 && y is >= 0 and <= 100_000;
    private static bool TryParse<T>(string? s, out T value) where T : struct, Enum => Enum.TryParse(s, ignoreCase: true, out value) && Enum.IsDefined(value);
}
