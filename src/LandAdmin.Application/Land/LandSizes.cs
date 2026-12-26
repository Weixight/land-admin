using LandAdmin.Contracts;
using LandAdmin.Domain.Land;

namespace LandAdmin.Application.Land;

/// <summary>Reads sizes sent to the API.</summary>
internal static class LandSizes
{
    public static bool TryParse(LandSizeDto? size, out AreaUnit unit)
    {
        unit = default;
        return size is not null && double.IsFinite(size.Quantity) && size.Quantity is > 0 and < 1e9
            && Enum.TryParse(size.Unit, ignoreCase: true, out unit) && Enum.IsDefined(unit);
    }

    /// <summary>For sizes on documents. Plots are refused, because a plot means a different size in each estate.</summary>
    public static bool TryToSquareMetres(LandSizeDto? size, out double? squareMetres)
    {
        squareMetres = null;
        if (!TryParse(size, out var unit) || unit == AreaUnit.Plot) return false;
        squareMetres = LandArea.ToSquareMetres(size!.Quantity, unit, plotSquareMetres: 0);
        return true;
    }
}
