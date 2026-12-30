using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>Gives land to subscribers: reserve it, confirm the allotment, or cancel and free it.</summary>
public sealed class Allocations(
    IApplicationDbContext db, ICurrentUser current, LandRegister register, AuditLog audit, TimeProvider clock)
{
    private const int MaxParcels = 200;

    /// <param name="status">Reserved, Allotted or Cancelled, or Ready for reserved land that is fully paid for.</param>
    /// <param name="search">Part of the subscriber's name, a file number, or the land.</param>
    public async Task<Result<IReadOnlyList<AllocationDto>>> ListAsync(string? status, string? search, int? skip, int? take, CancellationToken ct)
    {
        IQueryable<Allocation> found = db.Allocations;
        if (status.Clean() is { } text)
        {
            if (text.Equals("Ready", StringComparison.OrdinalIgnoreCase)) found = Ready();
            else if (!Enum.TryParse<AllocationStatus>(text, ignoreCase: true, out var wanted) || !Enum.IsDefined(wanted))
                return Error.Validation("status", "Choose reserved, ready, allotted or cancelled.");
            else found = found.Where(a => a.Status == wanted);
        }
        if (search.Clean() is { } words)
        {
            var land = LandSearch.Matching(db, words).Select(l => l.Id);
            found = found.Where(a => a.FileNumber == words || db.Subscribers.Any(s => s.Id == a.SubscriberId && s.Name.Contains(words)) || a.Parcels.Any(p => land.Contains(p.LandUnitId)));
        }
        return new Result<IReadOnlyList<AllocationDto>>(await ToDtosAsync(found.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).Page(skip, take), ct), null);
    }

    public async Task<AllocationCountsDto> CountsAsync(CancellationToken ct)
    {
        var by = await db.Allocations.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return new AllocationCountsDto(by.Values.Sum(), by.GetValueOrDefault(AllocationStatus.Reserved), await Ready().CountAsync(ct),
            by.GetValueOrDefault(AllocationStatus.Allotted), by.GetValueOrDefault(AllocationStatus.Cancelled));
    }

    /// <summary>Reserved land that is fully paid for, so it only waits to be allotted.</summary>
    internal IQueryable<Allocation> Ready() => db.Allocations.Where(a => a.Status == AllocationStatus.Reserved
        && db.Payments.Where(p => p.AllocationId == a.Id && p.VoidedAt == null).Sum(p => p.Amount) >= a.Price);

    public async Task<Result<AllocationDto>> GetAsync(Guid id, CancellationToken ct) =>
        (await ToDtosAsync(db.Allocations.Where(a => a.Id == id), ct)).SingleOrDefault() is { } found ? found : NoAllocation();

    public async Task<Result<AllocationDto>> ReserveAsync(CreateAllocationRequest req, CancellationToken ct)
    {
        var subscriber = await db.Subscribers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == req.SubscriberId, ct);
        if (subscriber is null) return Error.Validation("subscriberId", "Choose a subscriber from the list.");
        if (req.Parcels is not { Count: >= 1 and <= MaxParcels }) return Error.Validation("parcels", $"Choose 1 to {MaxParcels} pieces of land.");
        if (req.Parcels.Select(p => p.LandId).Distinct().Count() != req.Parcels.Count) return Error.Validation("parcels", "The same land is listed twice.");
        if (!req.Parcels.All(p => Money.IsValid(p.Price))) return Error.Validation("parcels", "Give each price in naira, zero or more, with up to two decimals.");
        if (req.Parcels.Sum(p => p.Price) > Money.Max) return Error.Validation("parcels", "The total price is too large.");
        if (req.AgreedOn > clock.Today()) return Error.Validation("agreedOn", "The date can't be in the future.");
        if (req.Months is < 0 or > PaymentSchedule.MaxMonths) return Error.Validation("months", $"Choose 0 to {PaymentSchedule.MaxMonths} monthly payments.");
        if (req.Months > 0 && (req.FirstPayment is not { } first || !Money.IsValid(first) || first >= req.Parcels.Sum(p => p.Price)))
            return Error.Validation("firstPayment", "Give a first payment that is less than the total price.");
        Realtor? realtor = null;
        CommissionTerms? terms = null;
        if (req.RealtorId is { } realtorId)
        {
            var agreed = await Commissions.AgreeAsync(db, realtorId, req.CommissionRate, ct);
            if (agreed.Error is { } refused) return refused;
            (realtor, terms) = agreed.Value;
        }
        var file = req.FileNumber.Clean();
        if (file?.Length > 60) return Error.Validation("fileNumber", "The file number can be up to 60 characters.");
        if (file is not null && await db.Allocations.AnyAsync(a => a.FileNumber == file, ct)) return Error.Conflict($"File number {file} is already on another allocation.");

        var ids = req.Parcels.Select(p => p.LandId).ToList();
        var lands = await db.LandUnits.Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        if (lands.Count != ids.Count) return Error.Validation("parcels", "One of these pieces of land is not in this estate.");

        Allocation allocation;
        try
        {
            allocation = new Allocation(subscriber.Id, file, req.AgreedOn ?? clock.Today(), req.Parcels.Select(p => (lands[p.LandId], p.Price)),
                req.FirstPayment, req.Months);
            if (realtor is not null) allocation.SoldThrough(realtor, terms!);
        }
        catch (InvalidOperationException e)
        {
            return Error.Conflict(e.Message);
        }
        db.Allocations.Add(allocation);
        audit.Record("allocation.reserved", "Allocation", allocation.Id.ToString(), $"{Names(lands.Values)} for {subscriber.Name} at {Money.Naira(allocation.Price)}{(realtor is null ? "" : $", through {realtor.Name} at {terms!.Rate:0.##}%")}");
        return await SaveAsync(allocation.Id, ct);
    }

    public async Task<Result<AllocationDto>> AllotAsync(Guid id, ConfirmAllocationRequest req, CancellationToken ct)
    {
        if (current.UserId is not { } userId) return Error.Unauthorized();
        var allocation = await db.Allocations.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (allocation is null) return NoAllocation();
        if (allocation.Status != AllocationStatus.Reserved) return Error.Conflict("Only reserved land can be allotted.");
        var remarks = req.Remarks.Clean();
        if (remarks?.Length > 1000) return Error.Validation("remarks", "Remarks can be up to 1,000 characters.");
        var balance = allocation.Price - await PaidAsync(id, ct);
        if (balance > 0 && !req.DespiteBalance) return Error.Conflict($"{Money.Naira(balance)} is still owed. Record the payment first, or choose to allot despite the balance.");

        allocation.Allot(userId, remarks, clock.GetUtcNow());
        audit.Record("allocation.allotted", "Allocation", id.ToString(), balance > 0 ? $"With {Money.Naira(balance)} still owed. {remarks}".TrimEnd() : remarks);
        return await SaveAsync(id, ct);
    }

    /// <summary>Frees the land. The payments stay on record, so the estate can see what it may have to refund.</summary>
    public async Task<Result<AllocationDto>> CancelAsync(Guid id, CancelAllocationRequest req, CancellationToken ct)
    {
        var allocation = await db.Allocations.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (allocation is null) return NoAllocation();
        if (allocation.Status == AllocationStatus.Cancelled) return Error.Conflict("This allocation is already cancelled.");
        if (req.Reason.Clean() is not { Length: <= 1000 } reason) return Error.Validation("reason", "Say why it is cancelled, in up to 1,000 characters.");

        var lands = await db.LandUnits.Where(l => l.AllocationId == id).ToListAsync(ct);
        allocation.Cancel(reason, lands, clock.GetUtcNow());
        audit.Record("allocation.cancelled", "Allocation", id.ToString(), $"{Names(lands)}: {reason}");
        return await SaveAsync(id, ct);
    }

    /// <param name="landId">One whole land, or empty for all of them.</param>
    public async Task<SalesSummaryDto> SummaryAsync(Guid? landId, CancellationToken ct)
    {
        var parcels = await (
            from l in db.LandUnits
            where l.Kind == LandKind.Allotment && (landId == null || l.ParentId == landId)
            select new
            {
                Kept = l.Use == LandUse.Reserved,
                Status = db.Allocations.Where(a => a.Id == l.AllocationId).Select(a => (AllocationStatus?)a.Status).FirstOrDefault(),
                Size = db.BoundarySurveys.Where(s => s.Id == l.SignedSurveyId).Select(s => (double?)s.SquareMetres).FirstOrDefault()
                    ?? db.PaperPlans.Where(p => p.Id == l.AdoptedPlanId).Select(p => p.SquareMetres).FirstOrDefault()
                    ?? l.AllottedSquareMetres ?? 0,
            }).ToListAsync(ct);
        var free = parcels.Where(p => p.Status is null && !p.Kept).ToList();

        var held = Held(landId);
        var price = await held.SumAsync(a => a.Price, ct);
        var paid = await db.Payments.Where(p => p.VoidedAt == null && held.Any(a => a.Id == p.AllocationId)).SumAsync(p => p.Amount, ct);
        var late = await LateAsync(landId, ct);
        var worst = late.Take(5).Select(a => a.Id).ToList();
        var subscribers = landId is null ? await db.Subscribers.CountAsync(ct) : await held.Select(a => a.SubscriberId).Distinct().CountAsync(ct);
        return new SalesSummaryDto(subscribers, free.Count,
            parcels.Count(p => p.Status == AllocationStatus.Reserved), parcels.Count(p => p.Status == AllocationStatus.Allotted),
            parcels.Count(p => p.Kept), free.Sum(p => p.Size), price, paid, price - paid,
            late.Sum(a => a.Overdue), (await ToDtosAsync(db.Allocations.Where(a => worst.Contains(a.Id)), ct)).OrderByDescending(a => a.Overdue).ToList());
    }

    private IQueryable<Allocation> Held(Guid? landId) => db.Allocations.Where(a => a.Status != AllocationStatus.Cancelled
        && (landId == null || db.LandUnits.Any(l => l.AllocationId == a.Id && l.ParentId == landId)));

    /// <summary>Allocations behind on their payment plan, the most owed first.</summary>
    internal async Task<IReadOnlyList<(Guid Id, decimal Overdue)>> LateAsync(Guid? landId, CancellationToken ct)
    {
        var today = clock.Today();
        return (await Held(landId).Where(a => a.AgreedOn < today)
                .Select(a => new { a.Id, a.Price, a.FirstPayment, a.Months, a.AgreedOn, Paid = db.Payments.Where(p => p.AllocationId == a.Id && p.VoidedAt == null).Sum(p => p.Amount) })
                .ToListAsync(ct))
            .Select(a => (a.Id, Overdue: new PaymentSchedule(a.Price, a.FirstPayment, a.Months, a.AgreedOn).Overdue(a.Paid, today)))
            .Where(a => a.Overdue > 0).OrderByDescending(a => a.Overdue).ToList();
    }

    internal static Error NoAllocation() => Error.NotFound("No such allocation here.");

    internal Task<decimal> PaidAsync(Guid allocationId, CancellationToken ct) =>
        db.Payments.Where(p => p.AllocationId == allocationId && p.VoidedAt == null).SumAsync(p => p.Amount, ct);

    internal Task<IReadOnlyList<AllocationDto>> OfSubscriberAsync(Guid subscriberId, CancellationToken ct) =>
        ToDtosAsync(db.Allocations.Where(a => a.SubscriberId == subscriberId).OrderByDescending(a => a.CreatedAt), ct);

    /// <summary>What these subscribers hold now, leaving out cancelled allocations.</summary>
    internal Task<IReadOnlyList<AllocationDto>> HeldByAsync(IReadOnlyCollection<Guid> subscriberIds, CancellationToken ct) =>
        ToDtosAsync(db.Allocations.Where(a => subscriberIds.Contains(a.SubscriberId) && a.Status != AllocationStatus.Cancelled), ct);

    private static string Names(IEnumerable<LandUnit> lands)
    {
        var references = lands.Select(l => l.Reference).Order().ToList();
        return references.Count <= 10 ? string.Join(", ", references) : $"{string.Join(", ", references.Take(10))} and {references.Count - 10} more";
    }

    private async Task<Result<AllocationDto>> SaveAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict("Someone else changed this land or its payments just now. Refresh and try again.");
        }
        return await GetAsync(id, ct);
    }

    internal async Task<IReadOnlyList<AllocationDto>> ToDtosAsync(IQueryable<Allocation> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking().Select(a => new
        {
            Allocation = a,
            Subscriber = db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => new { s.Name, s.Phone }).First(),
            Paid = db.Payments.Where(p => p.AllocationId == a.Id && p.VoidedAt == null).Sum(p => p.Amount),
        }).ToListAsync(ct);

        var landIds = rows.SelectMany(r => r.Allocation.Parcels).Select(p => p.LandUnitId).Distinct().ToList();
        var lands = (await register.ToDtosAsync(db.LandUnits.Where(l => landIds.Contains(l.Id)), ct)).ToDictionary(l => l.Id);
        var estateIds = lands.Values.Select(l => l.ParentId).Distinct().ToList();
        var estates = await db.LandUnits.Where(l => estateIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => new { l.Id, l.Reference, l.Name }, ct);

        var today = clock.Today();
        return rows.Select(r =>
        {
            var a = r.Allocation;
            var cancelled = a.Status == AllocationStatus.Cancelled;
            var next = cancelled ? null : a.Schedule.Next(r.Paid);
            return new AllocationDto(a.Id, a.FileNumber, a.Status.ToString(), a.SubscriberId, r.Subscriber.Name, r.Subscriber.Phone,
                a.Parcels.Select(p => (Parcel: p, Land: lands[p.LandUnitId])).Select(x => (x.Parcel, x.Land, Estate: estates[x.Land.ParentId!.Value]))
                    .OrderBy(x => x.Land.Reference).Select(x => new AllocatedParcelDto(
                        x.Land.Id, x.Land.Reference, x.Land.Name, x.Land.Block, x.Land.Use, x.Estate.Reference, x.Land.AllottedSize, LandRegister.SizeOf(x.Land), x.Parcel.Price,
                        x.Land.Label, x.Estate.Id, x.Estate.Name)).ToList(),
                a.Price, r.Paid, a.Price - r.Paid, a.AgreedOn, a.AllottedAt, a.CancelledAt, a.Remarks,
                a.FirstPayment, a.Months, a.Schedule.MonthlyPayment, a.Schedule.Standing(r.Paid, today).ToString(),
                cancelled ? 0 : a.Schedule.Overdue(r.Paid, today), next?.DueOn, next?.Amount);
        }).ToList();
    }
}
