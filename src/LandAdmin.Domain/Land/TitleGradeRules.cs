namespace LandAdmin.Domain.Land;

/// <summary>
/// What a survey must meet before a surveyor may sign it. These are working limits for RTK equipment, not a
/// quotation of any regulation: the Surveyor-General or the signing surveyor should confirm them before live use.
/// The mobile app checks the same limits as it captures (mobile/lib/survey/title_grade.dart).
/// </summary>
public static class TitleGradeRules
{
    public const double MaxHorizontalAccuracy = 0.03;
    public const double MaxMisclosure = 0.05;
    public const double MaxCorrectionAge = 10;
    public const double MaxHdop = 4;
    public const int MinSatellites = 5;
    public const int MinReadings = 5;

    /// <summary>Every reason this survey is not title-grade. Empty when it is.</summary>
    public static IReadOnlyList<string> Shortfalls(BoundarySurvey s)
    {
        if (s.Method == SurveyMethod.PhoneGps) return ["Measured with phone GPS, which is accurate to a few metres. Use an RTK receiver for title-grade."];
        if (s.Method == SurveyMethod.Practice) return ["Measured with the practice receiver, so these are not real positions."];

        var reasons = new List<string>();
        void Check(Func<SurveyPoint, bool> bad, string what)
        {
            var labels = s.Points.Where(bad).Select(p => p.Label).ToList();
            if (labels.Count > 0) reasons.Add($"{string.Join(", ", labels)}: {what}");
        }

        Check(p => p.Fix != FixQuality.RtkFixed, "not RTK fixed.");
        Check(p => p.HorizontalAccuracy > MaxHorizontalAccuracy, $"accuracy is worse than {MaxHorizontalAccuracy * 100:0} cm.");
        Check(p => p.Readings < MinReadings, $"fewer than {MinReadings} readings.");
        Check(p => p.Satellites < MinSatellites, $"fewer than {MinSatellites} satellites.");
        Check(p => p.Hdop > MaxHdop, "satellites were poorly spread.");
        Check(p => p.CorrectionAge is null or > MaxCorrectionAge, "corrections were missing or too old.");

        if (s.Misclosure is not { } gap)
            reasons.Add("The first beacon was not measured again at the end.");
        else if (s.ClosingFix != FixQuality.RtkFixed || s.ClosingAccuracy > MaxHorizontalAccuracy)
            reasons.Add("The closing check was not RTK fixed to title-grade accuracy.");
        else if (gap > MaxMisclosure)
            reasons.Add($"The closing check missed the first beacon by {gap * 100:0.0} cm. The limit is {MaxMisclosure * 100:0} cm.");
        return reasons;
    }
}
