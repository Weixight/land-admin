using LandAdmin.Domain.Common;

namespace LandAdmin.Domain.Land;

public enum LandKind
{
    /// <summary>An entire parcel, such as an estate's mother title.</summary>
    WholeLand = 1,

    /// <summary>A piece of a whole land set aside for one allottee.</summary>
    Allotment = 2,
}

/// <summary>A piece of land that can be surveyed: an entire parcel, or one allotment inside it.</summary>
public sealed class LandUnit : Entity, ITenantOwned
{
    private LandUnit() { }

    private LandUnit(Guid tenantId, LandKind kind, string reference, string name)
    {
        if (string.IsNullOrWhiteSpace(reference)) throw new ArgumentException("Give the land a reference.", nameof(reference));
        TenantId = tenantId;
        Kind = kind;
        Reference = reference.Trim();
        Name = name.Trim();
    }

    public static LandUnit Whole(Guid tenantId, string reference, string name) =>
        new(tenantId, LandKind.WholeLand, reference, name);

    /// <summary>Allots part of this land, on a plot, acre, hectare or square metre basis.</summary>
    public LandUnit Allot(string reference, string name, double quantity, AreaUnit basis, PlotSize plot)
    {
        if (Kind != LandKind.WholeLand) throw new InvalidOperationException("Only a whole land can be split into allotments.");
        if (!double.IsFinite(quantity) || quantity <= 0) throw new ArgumentException("The size must be more than zero.", nameof(quantity));
        Touch();
        return new LandUnit(TenantId, LandKind.Allotment, reference, name)
        {
            ParentId = Id,
            PlotSizeName = plot.Name,
            PlotSquareMetres = plot.SquareMetres,
            Basis = basis,
            Quantity = quantity,
            AllottedSquareMetres = LandArea.ToSquareMetres(quantity, basis, plot.SquareMetres),
        };
    }

    public Guid TenantId { get; private set; }
    public Guid? ParentId { get; private set; }
    public LandKind Kind { get; private set; }
    public string Reference { get; private set; } = "";
    public string Name { get; private set; } = "";

    /// <summary>
    /// The plot size an allotment was made with, so later changes to the estate's sizes don't alter it. A whole
    /// land has none: it follows the estate's standard size.
    /// </summary>
    public string? PlotSizeName { get; private set; }
    public double? PlotSquareMetres { get; private set; }
    public AreaUnit? Basis { get; private set; }
    public double? Quantity { get; private set; }

    /// <summary>The size promised to the allottee. The surveyed size is on the signed survey.</summary>
    public double? AllottedSquareMetres { get; private set; }

    /// <summary>The signed survey that gives this land its boundary.</summary>
    public Guid? SignedSurveyId { get; private set; }

    /// <summary>
    /// Goes up whenever this land, or an allotment in it, changes. Together with the row version it makes two
    /// people changing the same land at once collide, instead of both passing the overlap and size checks.
    /// </summary>
    public int Revision { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Touch() => Revision++;

    public void AdoptBoundary(BoundarySurvey survey)
    {
        if (survey.LandUnitId != Id || survey.Status != SurveyStatus.Signed)
            throw new InvalidOperationException("Only this land's own signed survey can set its boundary.");
        SignedSurveyId = survey.Id;
        Touch();
    }
}
