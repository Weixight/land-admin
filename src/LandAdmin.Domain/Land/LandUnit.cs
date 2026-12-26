using LandAdmin.Domain.Common;
using LandAdmin.Domain.Sales;

namespace LandAdmin.Domain.Land;

public enum LandKind
{
    /// <summary>An entire parcel, such as an estate's mother title.</summary>
    WholeLand = 1,

    /// <summary>A piece of a whole land set aside for one allottee.</summary>
    Allotment = 2,
}

public enum LandUse
{
    Residential = 1,
    Commercial = 2,
    Industrial = 3,

    /// <summary>Farms and plantations, usually given out in acres or hectares.</summary>
    Farmland = 4,
    Mixed = 5,

    /// <summary>Roads, drains, schools, open space and anything else the estate keeps. It can't be allocated.</summary>
    Reserved = 6,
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

    /// <param name="statedSquareMetres">The size on its title documents, used until the land has a boundary.</param>
    public static LandUnit Whole(Guid tenantId, string reference, string name, double? statedSquareMetres = null) =>
        new(tenantId, LandKind.WholeLand, reference, name) { StatedSquareMetres = statedSquareMetres };

    /// <summary>Allots part of this land, on a plot, acre, hectare or square metre basis.</summary>
    public LandUnit Allot(string reference, string name, double quantity, AreaUnit basis, PlotSize plot, LandUse? use = null, string? block = null)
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
            Use = use,
            Block = block,
            AllottedSquareMetres = LandArea.ToSquareMetres(quantity, basis, plot.SquareMetres),
        };
    }

    public Guid TenantId { get; private set; }
    public Guid? ParentId { get; private set; }
    public LandKind Kind { get; private set; }
    public string Reference { get; private set; } = "";
    public string Name { get; private set; } = "";

    /// <summary>The block of the layout this is in, such as "A".</summary>
    public string? Block { get; private set; }
    public LandUse? Use { get; private set; }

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

    /// <summary>A whole land's size according to its title documents.</summary>
    public double? StatedSquareMetres { get; private set; }

    /// <summary>The signed survey that gives this land its boundary.</summary>
    public Guid? SignedSurveyId { get; private set; }

    /// <summary>
    /// Where the layout puts this piece, on <see cref="OutlineGrid"/>. It draws the piece on the estate map until a
    /// paper plan or a signed survey gives it a real boundary.
    /// </summary>
    public IReadOnlyList<PlanePoint>? Outline { get; private set; }
    public PlanGrid? OutlineGrid { get; private set; }

    /// <summary>The digitized paper plan that gives this land its boundary until it has a signed survey.</summary>
    public Guid? AdoptedPlanId { get; private set; }

    /// <summary>The allocation that holds this land now. Empty when it is free.</summary>
    public Guid? AllocationId { get; private set; }

    /// <summary>
    /// Goes up whenever this land, or an allotment in it, changes. Together with the row version it makes two
    /// people changing the same land at once collide, instead of both passing the overlap and size checks.
    /// </summary>
    public int Revision { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Touch() => Revision++;

    public void Place(PlanGrid grid, IReadOnlyList<PlanePoint> corners)
    {
        if (Kind != LandKind.Allotment) throw new InvalidOperationException("Only an allotment is placed by a layout.");
        (OutlineGrid, Outline) = (grid, corners);
    }

    public void AdoptBoundary(BoundarySurvey survey)
    {
        if (survey.LandUnitId != Id || survey.Status != SurveyStatus.Signed)
            throw new InvalidOperationException("Only this land's own signed survey can set its boundary.");
        SignedSurveyId = survey.Id;
        Touch();
    }

    public void AdoptPlan(PaperPlan plan)
    {
        if (plan.LandUnitId != Id || !plan.IsAdopted)
            throw new InvalidOperationException("Only this land's own adopted plan can set its boundary.");
        AdoptedPlanId = plan.Id;
        Touch();
    }

    public void DropPlan()
    {
        AdoptedPlanId = null;
        Touch();
    }

    internal void HoldFor(Allocation allocation)
    {
        if (Kind != LandKind.Allotment) throw new InvalidOperationException("Set out the piece of land first, then allocate it.");
        if (Use == LandUse.Reserved) throw new InvalidOperationException($"{Reference} is kept by the estate, so it can't be allocated.");
        if (AllocationId is not null) throw new InvalidOperationException($"{Reference} is already allocated.");
        AllocationId = allocation.Id;
        Touch();
    }

    internal void Release(Allocation allocation)
    {
        if (AllocationId != allocation.Id) throw new InvalidOperationException($"{Reference} is not held by this allocation.");
        AllocationId = null;
        Touch();
    }
}
