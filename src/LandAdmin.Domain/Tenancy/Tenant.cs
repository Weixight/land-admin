using System.Text.RegularExpressions;
using LandAdmin.Domain.Common;
using LandAdmin.Domain.Land;

namespace LandAdmin.Domain.Tenancy;

public sealed partial class Tenant : Entity
{
    private readonly List<PlotSize> _plotSizes = [];

    private Tenant() { }

    public Tenant(string slug, string name, TenantKind kind, TenantBranding branding, Guid? parentStateTenantId = null)
    {
        if (!SlugPattern().IsMatch(slug))
            throw new ArgumentException("Slug must be 3-40 lowercase letters, digits or hyphens.", nameof(slug));
        if (kind == TenantKind.StateMinistry && parentStateTenantId is not null)
            throw new ArgumentException("A state ministry has no parent state.", nameof(parentStateTenantId));

        Slug = slug;
        Name = name;
        Kind = kind;
        Branding = branding;
        ParentStateTenantId = parentStateTenantId;

        var standard = PlotSize.Standard();
        _plotSizes.Add(standard);
        StandardPlotSizeId = standard.Id;
    }

    /// <summary>Short id used in URLs and the X-Tenant header, e.g. "oyo" or "greenfield-estate".</summary>
    public string Slug { get; private set; } = "";
    public string Name { get; private set; } = "";
    public TenantKind Kind { get; private set; }
    public TenantBranding Branding { get; private set; } = new();
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// For a private estate, the state ministry whose registry its mother title sits in.
    /// Estate hand-offs (C of O for an estate plot) go to this tenant.
    /// </summary>
    public Guid? ParentStateTenantId { get; private set; }

    /// <summary>The plot sizes allotted here, managed by this tenant's own administrator. There is always at least one.</summary>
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

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
    public void Rebrand(TenantBranding branding) => Branding = branding;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$")]
    private static partial Regex SlugPattern();
}
