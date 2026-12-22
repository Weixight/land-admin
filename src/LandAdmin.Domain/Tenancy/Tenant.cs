using System.Text.RegularExpressions;
using LandAdmin.Domain.Common;
using LandAdmin.Domain.Land;

namespace LandAdmin.Domain.Tenancy;

public sealed partial class Tenant : Entity
{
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

    /// <summary>What one plot measures here. New land records copy it.</summary>
    public double PlotSquareMetres { get; private set; } = LandArea.DefaultPlotSquareMetres;

    public void SetPlotSize(double squareMetres)
    {
        if (!LandArea.IsValidPlotSize(squareMetres))
            throw new ArgumentException("A plot must be between 50 and 100,000 square metres.", nameof(squareMetres));
        PlotSquareMetres = squareMetres;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
    public void Rebrand(TenantBranding branding) => Branding = branding;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$")]
    private static partial Regex SlugPattern();
}
