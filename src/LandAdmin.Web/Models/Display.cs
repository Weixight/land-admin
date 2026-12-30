using System.Globalization;
using LandAdmin.Client;
using LandAdmin.Contracts;

namespace LandAdmin.Web.Models;

public static class RoleLabels
{
    public static readonly string[] Staff =
        [RoleNames.EstateManager, RoleNames.SurveyOfficer, RoleNames.GisOfficer, RoleNames.Approver, RoleNames.Administrator];

    public static string For(string role) => role switch
    {
        RoleNames.LandOwner => "Land owner",
        RoleNames.SurveyOfficer => "Surveyor",
        RoleNames.GisOfficer => "Mapping officer",
        RoleNames.EstateManager => "Estate manager",
        RoleNames.Approver => "Owner or director",
        _ => role,
    };

    /// <summary>What the role lets someone do, for the person choosing it.</summary>
    public static string About(string role) => role switch
    {
        RoleNames.EstateManager => "allots land, records payments, manages plans",
        RoleNames.SurveyOfficer => "measures land, adopts plans, signs surveys",
        RoleNames.GisOfficer => "measures land and digitises plans",
        RoleNames.Approver => "sees everything, can cancel a payment",
        RoleNames.Administrator => "does all of these and manages the team",
        _ => "",
    };
}

/// <summary>What the signed-in person may do in the company, to decide which buttons they see.</summary>
public static class Access
{
    private static bool Any(ApiSession? s, params string[] roles) => s?.Workspace is { } w && roles.Any(w.Roles.Contains);
    public static bool CanSell(this ApiSession? s) => Any(s, RoleNames.EstateManager, RoleNames.Administrator);
    public static bool SeesSales(this ApiSession? s) => s.CanSell() || Any(s, RoleNames.Approver);
    public static bool CanMeasure(this ApiSession? s) => s.CanSell() || Any(s, RoleNames.SurveyOfficer, RoleNames.GisOfficer);
    public static bool CanAdopt(this ApiSession? s) => s.CanSell() || Any(s, RoleNames.SurveyOfficer);
    public static bool CanVoid(this ApiSession? s) => Any(s, RoleNames.Approver, RoleNames.Administrator);
    public static bool CanSign(this ApiSession? s) => Any(s, RoleNames.SurveyOfficer);
    public static bool IsAdmin(this ApiSession? s) => Any(s, RoleNames.Administrator);
}

/// <summary>Small formatting helpers shared by the views.</summary>
public static class Display
{
    public const double Acre = 4046.8564224;
    private static readonly CultureInfo Text = CultureInfo.InvariantCulture;
    private static readonly TimeSpan Lagos = TimeSpan.FromHours(1);

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow + Lagos);

    public static string Naira(decimal n) => (n < 0 ? "−₦" : "₦") + Math.Abs(n).ToString(n == decimal.Truncate(n) ? "#,0" : "#,0.00", Text);

    /// <summary>A total people take in at a glance: ₦412.5 million.</summary>
    public static string Short(decimal n) =>
        n >= 1_000_000_000 ? "₦" + (n / 1_000_000_000).ToString("0.##", Text) + " billion" : n >= 1_000_000 ? "₦" + (n / 1_000_000).ToString("0.#", Text) + " million" : Naira(n);

    public static string Day(DateOnly d) => d.ToString("d MMM yyyy", Text);
    public static string Day(DateTimeOffset t) => t.ToOffset(Lagos).ToString("d MMM yyyy", Text);
    public static string Time(DateTimeOffset t) => t.ToOffset(Lagos).ToString("d MMM yyyy, HH:mm", Text);

    public static string Metres(double m2) => m2.ToString("#,0", Text) + " m²";
    public static string Number(double n, int digits = 1) => n.ToString("#,0." + new string('#', digits), Text);

    /// <summary>A size the way it is spoken of: plots and m² for a plot, acres and hectares for a farm.</summary>
    public static string Size(double m2) => m2 >= Acre ? $"{Number(m2 / Acre)} acres ({Number(m2 / 10_000)} ha)" : Metres(m2);

    public static string Size(LandSizeDto s) => $"{Number(s.Quantity, 4)} {(s.Unit == "SquareMetre" ? "m²" : s.Unit.ToLowerInvariant() + (s.Quantity == 1 ? "" : "s"))}";

    public static string NameOf(LandDto l) => l.Name.Length > 0 ? l.Name : l.Reference;

    public static string Parcels(AllocationDto a) => Parcels(a.Parcels.Select(p => (p.Label, p.Use)).ToList());

    private static string Parcels(IReadOnlyList<(string Label, string? Use)> p)
    {
        var word = p.All(x => x.Use == "Farmland") ? "Parcel" : "Plot";
        var names = p.Count > 6 ? $"{string.Join(", ", p.Take(5).Select(x => x.Label))} and {p.Count - 5} more"
            : p.Count > 1 ? $"{string.Join(", ", p.SkipLast(1).Select(x => x.Label))} and {p[^1].Label}" : p[0].Label;
        return $"{word}{(p.Count > 1 ? "s" : "")} {names}";
    }

    public static string EstateOf(AllocationDto a) => a.Parcels[0].EstateName is { Length: > 0 } name ? name : a.Parcels[0].EstateReference;

    /// <summary>The estate's own number, or else one made from the record's id.</summary>
    public static string NumberOf(AllocationDto a) => a.FileNumber ?? "AL-" + a.Id.ToString("N")[^8..].ToUpperInvariant();

    public static string Plan(AllocationDto a) => a.Months == 0 ? "All at once" : $"{Naira(a.FirstPayment)} first, then {a.Months} monthly payments of {Naira(a.MonthlyPayment)}";

    public static string Next(AllocationDto a) =>
        a.Balance <= 0 ? "None, fully paid" : a.Overdue > 0 ? $"{Naira(a.Overdue)} overdue" : $"{Naira(a.NextDueAmount ?? a.Balance)} by {Day(a.NextDueOn ?? a.AgreedOn)}";

    public static readonly (string Value, string Text)[] Methods =
        [("BankTransfer", "Bank transfer"), ("BankDeposit", "Bank deposit"), ("Cheque", "Cheque"), ("Pos", "POS"), ("Cash", "Cash"), ("Other", "Other")];

    public static string Method(string value) => Methods.FirstOrDefault(m => m.Value == value).Text ?? value;

    /// <summary>The colour of a piece of land on the map.</summary>
    public static string State(LandDto l) => l.Availability switch
    {
        "Available" => "free",
        "Kept" => "kept",
        _ => l.Standing switch { "Paying" => "paying", "Overdue" => "late", "Paid" => "paid", _ => "held" },
    };

    public static string State(AllocationDto a) => a.Status == "Cancelled" ? "free" : a.Standing switch { "Overdue" => "late", "Paid" => "paid", _ => "paying" };

    public static string StateText(string state) => state switch
    {
        "free" => "Available", "kept" => "Kept by the estate", "paying" => "Paying", "late" => "Overdue", "paid" => "Fully paid", _ => "Held",
    };

    public static string Measured(LandDto l) => l.SurveyedSquareMetres is not null ? "Signed survey" : l.PlanSquareMetres is not null ? "From paper plan" : "From the layout";
    public static double SizeOf(LandDto l) => l.SurveyedSquareMetres ?? l.PlanSquareMetres ?? l.AllottedSquareMetres ?? l.StatedSquareMetres ?? 0;

    public static string Record(SurveyRecordDto r) => (r.Kind, r.Method) switch
    {
        ("Plan", null) => "Paper plan, scan only",
        ("Plan", _) => "Paper plan",
        (_, "RtkReceiver") => "Survey device",
        (_, "PhoneGps") => "Phone GPS",
        (_, "Practice") => "Practice survey",
        _ => "Survey",
    };

    public static string RecordState(SurveyRecordDto r) => r.Status switch
    {
        "Imported" => "Not digital yet", "Digitized" => "Draft boundary", "Adopted" => "In use as the boundary", "Submitted" => "Waiting for a surveyor", _ => r.Status,
    };

    public static readonly (string Role, string Text)[] RoleColumns = RoleLabels.Staff.Select(r => (r, RoleLabels.For(r))).ToArray();

    /// <summary>A colour for someone's initials that stays the same everywhere they appear.</summary>
    public static string Tone(string name) => new[] { "plum", "gold", "teal", "land", "red", "slate" }[name.Sum(c => c) % 6];

    /// <summary>How much of the price is paid, from 0 to 100.</summary>
    public static int Percent(AllocationDto a) => a.Price <= 0 ? 100 : (int)Math.Clamp(Math.Floor(a.Paid / a.Price * 100), 0, 100);
    public static string Rate(decimal percent) => percent.ToString("0.##", Text) + "%";
    public static string Earned(string timing) => timing == "WhenPaidUp" ? "earned when the land is fully paid for" : "earned as the subscriber pays";

    /// <summary>Reads a percentage someone typed, with or without the sign.</summary>
    public static decimal? ReadRate(string? text) => ReadMoney(text?.Replace("%", ""));
    public static string Width(double percent) => FormattableString.Invariant($"width: {Math.Clamp(percent, 0, 100):0.#}%");

    public static (string Tone, string Text) Pill(AllocationDto a) => a.Status switch
    {
        "Cancelled" => ("slate", "Cancelled"), "Allotted" => ("land", "Allotted"), _ => a.Balance <= 0 ? ("teal", "Ready to allot") : ("gold", "Reserved"),
    };

    public static (string Tone, string Text) Pill(SurveyRecordDto r) => r.Status switch
    {
        "Submitted" => ("gold", "Waiting"), "Signed" => ("land", "Signed"), "Returned" => ("red", "Sent back"), "Superseded" => ("slate", "Replaced"),
        "Imported" => ("gold", "Not traced yet"), "Digitized" => ("gold", "Draft"), "Adopted" => ("land", "In use"), _ => ("slate", r.Status),
    };

    public static string NameOf(SurveyRecordDto r) => r.LandName.Length > 0 ? r.LandName : r.LandReference;

    public static string Month(DateOnly d) => d.ToString("MMMM yyyy", Text);
    public static string Greeting => (DateTime.UtcNow + Lagos).Hour switch { < 12 => "Good morning", < 17 => "Good afternoon", _ => "Good evening" };
    public static string Count(int n, string one, string? many = null) => $"{n.ToString("#,0", Text)} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>Printed on a receipt. Made from the payment's id, so printing it again gives the same number.</summary>
    public static string ReceiptNumber(PaymentDto p) => "RC-" + p.Id.ToString("N")[^8..].ToUpperInvariant();

    /// <summary>The picture and colour for an entry in the activity log.</summary>
    public static (string Icon, string Tone) Look(AuditEntryDto e) => e.Action.Split('.')[0] switch
    {
        "payment" => ("money", "gold"), "realtor" or "commission" => ("percent", "teal"), "allocation" => ("allot", "plum"), "subscriber" => ("people", "plum"), "survey" => ("survey", "teal"), "plan" => ("plan", "teal"),
        "land" => ("map", "land"), "settings" => ("size", "land"), "company" => ("build", "slate"), "reminder" => ("send", "red"), _ => ("team", "slate"),
    };

    public static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
        };
    }

    /// <summary>An audit entry as a sentence, for example "granted the Estate manager role".</summary>
    /// <summary>Names a survey grid, such as WGS 84, UTM zone 31.</summary>
    public static string Grid(string? grid) => grid is { Length: > 5 } ? $"{(grid.StartsWith("Minna", StringComparison.Ordinal) ? "Minna" : "WGS 84")}, UTM zone {grid[^2..]}" : "not known";

    public static string Describe(AuditEntryDto e) => Sentence(e)
        .Replace("TitleGrade", "title-grade").Replace("Indicative", "not title-grade").Replace("BankTransfer", "bank transfer").Replace("BankDeposit", "bank deposit");

    private static string Sentence(AuditEntryDto e) => e.Action switch
    {
        "company.set_up" or "tenant.created" => "set the company up",
        "company.renamed" => $"changed the company's name to {e.Remarks}",
        "member.role_granted" => $"gave someone the {RoleLabels.For(e.Remarks ?? "")} role",
        "member.role_revoked" => $"removed the {RoleLabels.For(e.Remarks ?? "")} role from someone",
        "member.joined" => $"joined as {RoleLabels.For(e.Remarks ?? "")}",
        "settings.plot_sizes_changed" => $"changed the plot sizes: {e.Remarks}",
        "land.added" => $"added the land {e.Remarks}",
        "land.allotted" => $"set out {e.Remarks}",
        "land.set_out" => $"set out {e.Remarks}",
        "land.removed" => $"removed {e.Remarks}",
        "survey.submitted" => $"sent a survey of {e.Remarks}",
        "survey.signed" => $"signed the survey of {e.Remarks}",
        "survey.returned" => $"returned the survey of {e.Remarks}",
        "plan.imported" => $"added a paper plan of {e.Remarks}",
        "plan.described" => $"changed the details of the plan of {e.Remarks}",
        "plan.digitized" => $"digitised the plan of {e.Remarks}",
        "plan.adopted" => $"made the paper plan the boundary of {e.Remarks}",
        "plan.reopened" => $"reopened the plan of {e.Remarks}",
        "plan.removed" => $"removed the plan of {e.Remarks}",
        "subscriber.added" => $"added the subscriber {e.Remarks}",
        "subscriber.changed" => $"changed the details of {e.Remarks}",
        "allocation.reserved" => $"reserved {e.Remarks}",
        "allocation.allotted" => $"allotted reserved land. {e.Remarks}".TrimEnd(),
        "allocation.cancelled" => $"cancelled the allocation of {e.Remarks}",
        "payment.recorded" => $"recorded a payment of {e.Remarks}",
        "payment.voided" => $"cancelled a payment of {e.Remarks}",
        "realtor.added" => $"added the realtor {e.Remarks}",
        "realtor.changed" => $"changed the realtor {e.Remarks}",
        "commission.terms_changed" => $"changed the usual commission to {e.Remarks}",
        "commission.realtor_named" => $"named the realtor for a sale: {e.Remarks}",
        "commission.realtor_removed" => $"removed the realtor {e.Remarks} from a sale",
        "commission.rate_changed" => $"changed the commission on a sale: {e.Remarks}",
        "commission.paid" => $"recorded commission of {e.Remarks}",
        "commission.payout_voided" => $"cancelled a commission payout of {e.Remarks}",
        "reminder.sent" => $"sent a payment reminder. {e.Remarks}".TrimEnd(),
        _ => e.Action.Replace('.', ' ').Replace('_', ' '),
    };

    /// <summary>Reads an amount someone typed, with or without the naira sign and commas.</summary>
    public static decimal? ReadMoney(string? text) =>
        decimal.TryParse(text?.Replace("₦", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, Text, out var n) ? n : null;
}

/// <summary>What map.js draws.</summary>
public sealed record MapData(IReadOnlyList<double[]> Boundary, IReadOnlyList<MapPlot> Plots)
{
    public static MapData Of(EstateMapDto map, IEnumerable<LandDto> plots)
    {
        var known = plots.ToDictionary(p => p.Id);
        return new MapData(Pairs(map.Boundary), map.Parcels.Select(p =>
        {
            var land = known.GetValueOrDefault(p.LandId);
            var state = land is null ? "held" : Display.State(land);
            return new MapPlot(p.LandId, p.Label, land?.Name ?? "", state, land is null ? "" : Display.StateText(state), Pairs(p.Corners));
        }).ToList());
    }

    /// <summary>For a subscriber: the shapes only, with nothing about who holds the other plots.</summary>
    public static MapData Plain(EstateMapDto map, IReadOnlyCollection<Guid> mine) =>
        new(Pairs(map.Boundary), map.Parcels.Select(p => new MapPlot(p.LandId, p.Label, "", mine.Contains(p.LandId) ? "paid" : "free", "", Pairs(p.Corners))).ToList());

    private static List<double[]> Pairs(IReadOnlyList<MapPoint> corners) => corners.Select(c => new[] { c.East, c.North }).ToList();
}

public sealed record MapPlot(Guid Id, string Label, string Name, string State, string About, IReadOnlyList<double[]> Corners);
