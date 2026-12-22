namespace LandAdmin.Domain.Land;

/// <summary>The basis land is allocated and reported on.</summary>
public enum AreaUnit
{
    Plot = 1,
    Acre = 2,
    Hectare = 3,
    SquareMetre = 4,
}

public static class LandArea
{
    public const double SquareMetresPerSquareFoot = 0.09290304;
    public const double SquareMetresPerAcre = 4046.8564224;
    public const double SquareMetresPerHectare = 10_000;

    /// <summary>One plot of 60 ft by 120 ft. A plot has no legal size, so each ministry or estate can set its own.</summary>
    public const double DefaultPlotSquareMetres = 60 * 120 * SquareMetresPerSquareFoot;

    public static double ToSquareMetres(double quantity, AreaUnit unit, double plotSquareMetres) => quantity * unit switch
    {
        AreaUnit.Plot => plotSquareMetres,
        AreaUnit.Acre => SquareMetresPerAcre,
        AreaUnit.Hectare => SquareMetresPerHectare,
        AreaUnit.SquareMetre => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(unit)),
    };

    public static bool IsValidPlotSize(double squareMetres) => squareMetres is >= 50 and <= 100_000;
}
