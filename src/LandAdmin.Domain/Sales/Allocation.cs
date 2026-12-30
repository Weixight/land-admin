using LandAdmin.Domain.Common;
using LandAdmin.Domain.Land;

namespace LandAdmin.Domain.Sales;

public enum AllocationStatus
{
    /// <summary>Held for the subscriber, who may still be paying. Nobody else can be given the land.</summary>
    Reserved = 1,

    /// <summary>The estate has confirmed that the land is the subscriber's.</summary>
    Allotted = 2,

    /// <summary>Ended, and the land is free again. Kept for the record.</summary>
    Cancelled = 3,
}

/// <summary>One piece of land in an allocation, at the price agreed for it.</summary>
public sealed class AllocatedParcel
{
    private AllocatedParcel() { }

    internal AllocatedParcel(Guid landUnitId, decimal price) => (LandUnitId, Price) = (landUnitId, price);

    public Guid LandUnitId { get; private set; }
    public decimal Price { get; private set; }
}

/// <summary>
/// One or more pieces of land given to one subscriber: a single plot, several plots, or a farm of hundreds of
/// acres. Each piece points back here while it is held, which is what stops it being sold twice.
/// </summary>
public sealed class Allocation : Entity
{
    private readonly List<AllocatedParcel> _parcels = [];

    private Allocation() { }

    public Allocation(Guid subscriberId, string? fileNumber, DateOnly agreedOn, IEnumerable<(LandUnit Land, decimal Price)> parcels,
        decimal? firstPayment = null, int months = 0)
    {
        SubscriberId = subscriberId;
        FileNumber = fileNumber;
        AgreedOn = agreedOn;
        foreach (var (land, price) in parcels)
        {
            if (price < 0) throw new ArgumentException("A price can't be less than zero.", nameof(parcels));
            land.HoldFor(this);
            _parcels.Add(new AllocatedParcel(land.Id, price));
        }
        if (_parcels.Count == 0) throw new ArgumentException("An allocation needs at least one piece of land.", nameof(parcels));
        Price = _parcels.Sum(p => p.Price);
        if (months is < 0 or > PaymentSchedule.MaxMonths) throw new ArgumentException("The number of months is out of range.", nameof(months));
        Months = months;
        FirstPayment = months == 0 ? Price : firstPayment ?? 0;
        if (FirstPayment < 0 || FirstPayment > Price) throw new ArgumentException("The first payment can't be more than the price.", nameof(firstPayment));
    }

    public Guid SubscriberId { get; private set; }

    /// <summary>The estate's own number for this allocation, if it uses one.</summary>
    public string? FileNumber { get; private set; }
    public DateOnly AgreedOn { get; private set; }
    public AllocationStatus Status { get; private set; } = AllocationStatus.Reserved;

    /// <summary>The total of the parcels' prices, in naira.</summary>
    public decimal Price { get; private set; }

    /// <summary>Due on the day it was agreed. The rest follows in equal monthly payments.</summary>
    public decimal FirstPayment { get; private set; }
    public int Months { get; private set; }
    public PaymentSchedule Schedule => new(Price, FirstPayment, Months, AgreedOn);
    public DateTimeOffset? AllottedAt { get; private set; }
    public Guid? AllottedByUserId { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? Remarks { get; private set; }

    /// <summary>Goes up with each payment, so two people recording money at once collide instead of both passing the balance check.</summary>
    public int Revision { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyList<AllocatedParcel> Parcels => _parcels;

    /// <summary>Who brought the buyer. Null when the company sold it itself.</summary>
    public Guid? RealtorId { get; private set; }
    public decimal? CommissionRate { get; private set; }
    public CommissionTiming? CommissionTiming { get; private set; }

    /// <summary>Copied from the company or the realtor when they were named, so later changes don't touch this sale.</summary>
    public CommissionTerms? Commission => RealtorId is null ? null : new(CommissionRate!.Value, CommissionTiming!.Value);

    public void Touch() => Revision++;

    /// <summary>Names the realtor and the terms agreed for this sale.</summary>
    public void SoldThrough(Realtor realtor, CommissionTerms terms)
    {
        if (Status == AllocationStatus.Cancelled) throw new InvalidOperationException("This allocation is cancelled.");
        CommissionTerms.RequireRate(terms.Rate);
        (RealtorId, CommissionRate, CommissionTiming) = (realtor.Id, terms.Rate, terms.Timing);
        Touch();
    }

    public void SoldDirectly()
    {
        (RealtorId, CommissionRate, CommissionTiming) = (null, null, null);
        Touch();
    }

    /// <summary>What the realtor has earned here so far. Nothing on a sale that was cancelled.</summary>
    public decimal CommissionEarned(decimal paid) => Status == AllocationStatus.Cancelled ? 0 : Commission?.Earned(Price, paid) ?? 0;

    public void Allot(Guid userId, string? remarks, DateTimeOffset at)
    {
        if (Status != AllocationStatus.Reserved) throw new InvalidOperationException("Only reserved land can be allotted.");
        Status = AllocationStatus.Allotted;
        (AllottedByUserId, AllottedAt, Remarks) = (userId, at, remarks);
        Touch();
    }

    /// <param name="lands">The land this allocation holds, which becomes free again.</param>
    public void Cancel(string reason, IEnumerable<LandUnit> lands, DateTimeOffset at)
    {
        if (Status == AllocationStatus.Cancelled) throw new InvalidOperationException("This allocation is already cancelled.");
        Status = AllocationStatus.Cancelled;
        (CancelledAt, Remarks) = (at, reason);
        foreach (var land in lands) land.Release(this);
        Touch();
    }
}
