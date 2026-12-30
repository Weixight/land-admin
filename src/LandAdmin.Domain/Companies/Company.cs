using LandAdmin.Domain.Common;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;

namespace LandAdmin.Domain.Companies;

/// <summary>
/// The estate company this installation belongs to. Each company runs its own copy of the app on its own
/// database, so there is one of these, made when the app is first set up.
/// </summary>
public sealed class Company : Entity
{
    private readonly List<PlotSize> _plotSizes = [];

    private Company() { }

    public Company(string name, string? legalName = null)
    {
        Rename(name, legalName);
        var standard = PlotSize.Standard();
        _plotSizes.Add(standard);
        StandardPlotSizeId = standard.Id;
    }

    /// <summary>The name people know it by, shown across the apps.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The name printed on letters and receipts, such as "Greenfield Estate Ltd".</summary>
    public string LegalName { get; private set; } = "";

    public void Rename(string name, string? legalName)
    {
        name = name.Trim();
        legalName = legalName?.Trim();
        if (name.Length is < 2 or > MaxName) throw new ArgumentException($"Enter the company's name, up to {MaxName} characters.");
        if (legalName?.Length > MaxName) throw new ArgumentException($"The name on letters can be up to {MaxName} characters.");
        (Name, LegalName) = (name, string.IsNullOrEmpty(legalName) ? name : legalName);
    }

    public const int MaxName = 200;

    /// <summary>What a realtor gets unless something else is agreed. Sales already made keep their own terms.</summary>
    public CommissionTerms Commission => new(CommissionRate, CommissionTiming);
    public decimal CommissionRate { get; private set; } = 10;
    public CommissionTiming CommissionTiming { get; private set; } = CommissionTiming.AsPaid;

    public void ChangeCommission(CommissionTerms terms)
    {
        CommissionTerms.RequireRate(terms.Rate);
        (CommissionRate, CommissionTiming) = (terms.Rate, terms.Timing);
    }

    /// <summary>The plot sizes allotted here, managed by its administrator. There is always at least one.</summary>
    public IReadOnlyList<PlotSize> PlotSizes => _plotSizes;

    /// <summary>The size "one plot" means here unless another is chosen.</summary>
    public PlotSize StandardPlotSize => _plotSizes.Single(p => p.Id == StandardPlotSizeId);
    public Guid StandardPlotSizeId { get; private set; }

    public PlotSize AddPlotSize(string? name, double? widthFeet, double? depthFeet, double? squareMetres)
    {
        var size = new PlotSize(name, widthFeet, depthFeet, squareMetres);
        RequireFreeName(size.Name, except: null);
        _plotSizes.Add(size);
        return size;
    }

    /// <summary>Allotments already made keep the size they were made with.</summary>
    public void ChangePlotSize(PlotSize size, string? name, double? widthFeet, double? depthFeet, double? squareMetres)
    {
        RequireFreeName(new PlotSize(name, widthFeet, depthFeet, squareMetres).Name, except: size);
        size.Change(name, widthFeet, depthFeet, squareMetres);
    }

    public void MakeStandard(PlotSize size) => StandardPlotSizeId = size.Id;

    public void RemovePlotSize(PlotSize size)
    {
        if (size.Id == StandardPlotSizeId) throw new InvalidOperationException("Make another size the standard one first.");
        _plotSizes.Remove(size);
    }

    private void RequireFreeName(string name, PlotSize? except)
    {
        if (_plotSizes.Any(p => p != except && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"There is already a plot size called {name}.");
    }
}
