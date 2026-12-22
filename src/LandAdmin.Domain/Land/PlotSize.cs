using System.Globalization;

namespace LandAdmin.Domain.Land;

/// <summary>A size of plot that a ministry or estate allots, such as 60 ft by 120 ft or 500 m².</summary>
public sealed class PlotSize
{
    public const double FeetPerMetre = 1 / 0.3048;

    private PlotSize() { }

    /// <summary>Give both sides in feet, or else the area.</summary>
    public PlotSize(string? name, double? widthFeet, double? depthFeet, double? squareMetres) => Change(name, widthFeet, depthFeet, squareMetres);

    public static PlotSize Standard() => new(null, 60, 120, null);

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Name { get; private set; } = "";
    public double? WidthFeet { get; private set; }
    public double? DepthFeet { get; private set; }
    public double SquareMetres { get; private set; }

    internal void Change(string? name, double? widthFeet, double? depthFeet, double? squareMetres)
    {
        if (widthFeet is null != depthFeet is null) throw new ArgumentException("Give both the width and the depth.");
        if (widthFeet <= 0 || depthFeet <= 0) throw new ArgumentException("The width and depth must be more than zero.");
        var area = widthFeet * depthFeet * LandArea.SquareMetresPerSquareFoot ?? squareMetres
            ?? throw new ArgumentException("Give the width and depth in feet, or the area in square metres.");
        if (!LandArea.IsValidPlotSize(area)) throw new ArgumentException("A plot must be between 50 and 100,000 square metres.");
        name = name?.Trim();
        if (name?.Length > 60) throw new ArgumentException("The name can be up to 60 characters.");

        (WidthFeet, DepthFeet, SquareMetres) = (widthFeet, depthFeet, area);
        Name = !string.IsNullOrEmpty(name) ? name
            : widthFeet is null ? string.Create(CultureInfo.InvariantCulture, $"{area:#,0.##} m²")
            : string.Create(CultureInfo.InvariantCulture, $"{widthFeet:0.##} × {depthFeet:0.##} ft");
    }
}
