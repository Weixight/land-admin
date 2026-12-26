using System.Text.RegularExpressions;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Domain.Land;

namespace LandAdmin.Application.Sales;

/// <summary>Finds land the way people say it: by its full reference, or as the short A12 written on the map.</summary>
internal static partial class LandSearch
{
    public static IQueryable<LandUnit> Matching(IApplicationDbContext db, string text)
    {
        if (ShortName().Match(text) is { Success: true } m)
        {
            var ending = $"-{m.Groups[1].Value}-{int.Parse(m.Groups[2].Value):000}";
            return db.LandUnits.Where(l => l.Reference.EndsWith(ending));
        }
        // Every reference has letters and digits; one or two characters would match nearly all of them.
        return db.LandUnits.Where(l => text.Length > 2 && l.Reference.Contains(text));
    }

    [GeneratedRegex(@"^([A-Za-z]{1,3})(\d{1,5})$")]
    private static partial Regex ShortName();
}
