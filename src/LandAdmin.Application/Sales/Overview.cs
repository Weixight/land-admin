using LandAdmin.Application.Audit;
using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Sales;
using LandAdmin.Domain.Companies;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>What the front page, the reports, the overdue list and the search box show about the whole company.</summary>
public sealed class Overview(
    IApplicationDbContext db, ICurrentUser current, Allocations allocations, LandRegister register,
    ISmsSender sms, AuditLog audit, TimeProvider clock)
{
    private const string Reminded = "reminder.sent";
    private const int Months = 12, MostOverdue = 500, HitsOfAKind = 5, NamesShown = 3;

    /// <summary>Survey staff see land but not money.</summary>
    private bool SeesSales => current.Roles.Any(r => r is CompanyRole.EstateManager or CompanyRole.Approver or CompanyRole.Administrator);

    public async Task<SalesReportDto> ReportAsync(CancellationToken ct)
    {
        var today = clock.Today();
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - Months);
        var counted = db.Payments.Where(p => p.VoidedAt == null);
        var byMonth = await counted.Where(p => p.PaidOn >= first).GroupBy(p => new { p.PaidOn.Year, p.PaidOn.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count(), Amount = g.Sum(p => p.Amount) }).ToListAsync(ct);
        var byMethod = await counted.GroupBy(p => p.Method).Select(g => new { g.Key, Count = g.Count(), Amount = g.Sum(p => p.Amount) }).ToListAsync(ct);

        var estates = new List<EstateSalesDto>();
        foreach (var land in await register.ListAsync(ct))
        {
            var s = await allocations.SummaryAsync(land.Id, ct);
            estates.Add(new EstateSalesDto(land.Id, land.Reference, land.Name, land.SurveyedSquareMetres ?? land.PlanSquareMetres ?? land.StatedSquareMetres,
                land.AllotmentCount, s.AvailableParcels, s.AvailableSquareMetres, s.Price, s.Paid, s.Balance, s.Overdue));
        }
        return new SalesReportDto(
            Enumerable.Range(0, Months).Select(i => first.AddMonths(i)).Select(m =>
                byMonth.Find(x => x.Year == m.Year && x.Month == m.Month) is { } x ? new MonthReceivedDto(m, x.Count, x.Amount) : new MonthReceivedDto(m, 0, 0)).ToList(),
            byMethod.OrderByDescending(m => m.Amount).Select(m => new MethodReceivedDto(m.Key.ToString(), m.Count, m.Amount)).ToList(),
            estates, byMethod.Sum(m => m.Count));
    }

    /// <summary>Everyone who is behind, the longest first.</summary>
    public async Task<IReadOnlyList<OverdueDto>> OverdueAsync(CancellationToken ct)
    {
        var today = clock.Today();
        var ids = (await allocations.LateAsync(null, ct)).Take(MostOverdue).Select(a => a.Id).ToList();
        var late = await allocations.ToDtosAsync(db.Allocations.Where(a => ids.Contains(a.Id)), ct);
        var keys = ids.Select(id => id.ToString()).ToList();
        var reminders = await db.AuditEntries.Where(e => e.Action == Reminded && keys.Contains(e.EntityId!))
            .GroupBy(e => e.EntityId!).Select(g => new { g.Key, At = g.Max(e => e.CreatedAt) }).ToDictionaryAsync(g => g.Key, g => g.At, ct);
        return late.Select(a => new OverdueDto(a, today.DayNumber - a.NextDueOn!.Value.DayNumber, reminders.TryGetValue(a.Id.ToString(), out var at) ? at : null))
            .OrderByDescending(o => o.DaysLate).ThenByDescending(o => o.Allocation.Overdue).ToList();
    }

    public async Task<Result<ReminderDto>> ReminderAsync(Guid allocationId, CancellationToken ct)
    {
        var found = await allocations.GetAsync(allocationId, ct);
        if (found.Error is { } error) return error;
        var a = found.Value!;
        if (a.Overdue <= 0) return Error.Conflict("Nothing is overdue on this allocation.");

        var company = await db.Companies.Select(c => c.Name).SingleAsync(ct);
        var days = clock.Today().DayNumber - a.NextDueOn!.Value.DayNumber;
        var land = a.Parcels.Count > 3 ? $"{a.Parcels.Count} pieces of land" : string.Join(", ", a.Parcels.Select(p => (p.Use == nameof(LandUse.Farmland) ? "parcel " : "plot ") + p.Label));
        var place = a.Parcels[0].EstateName is { Length: > 0 } name ? name : a.Parcels[0].EstateReference;
        var at = await db.AuditEntries.Where(e => e.Action == Reminded && e.EntityId == allocationId.ToString()).MaxAsync(e => (DateTimeOffset?)e.CreatedAt, ct);
        return new ReminderDto(a.SubscriberPhone,
            $"Dear {a.SubscriberName}, NGN {a.Overdue:#,0.##} for {land} at {place} is {days} {(days == 1 ? "day" : "days")} late. Please pay it, or call us if you have already paid. {company}",
            sms.IsConnected, at);
    }

    /// <summary>Sends the reminder by SMS, at most once a day for each allocation.</summary>
    public async Task<Result<ReminderDto>> RemindAsync(Guid allocationId, CancellationToken ct)
    {
        var made = await ReminderAsync(allocationId, ct);
        if (made.Error is not null) return made;
        var reminder = made.Value!;
        if (!reminder.CanSend) return Error.Conflict("No SMS provider is connected yet, so nothing was sent. Copy the message and send it from your own phone.");
        if (reminder.RemindedAt > clock.GetUtcNow().AddDays(-1)) return Error.Conflict("A reminder was already sent in the last day.");

        await sms.SendAsync(reminder.Phone, reminder.Message, ct);
        audit.Record(Reminded, "Allocation", allocationId.ToString(), $"To {reminder.Phone}");
        await db.SaveChangesAsync(ct);
        return reminder with { RemindedAt = clock.GetUtcNow() };
    }

    public async Task<WorkWaitingDto> WorkAsync(CancellationToken ct)
    {
        var surveys = db.BoundarySurveys.Where(s => s.Status == SurveyStatus.Submitted);
        var surveyCount = await surveys.CountAsync(ct);
        var surveyLands = await surveys.OrderBy(s => s.CreatedAt).Take(NamesShown).Join(db.LandUnits, s => s.LandUnitId, l => l.Id, (_, l) => l.Name == "" ? l.Reference : l.Name).ToListAsync(ct);
        var plans = (await db.PaperPlans.Where(p => p.AdoptedAt == null)
                .Join(db.LandUnits.Where(l => l.AdoptedPlanId == null && l.SignedSurveyId == null), p => p.LandUnitId, l => l.Id,
                    (p, l) => new { p.Id, p.CreatedAt, LandId = l.Id, Name = l.Name == "" ? l.Reference : l.Name })
                .ToListAsync(ct))
            .GroupBy(p => p.LandId).Select(g => g.MaxBy(p => p.CreatedAt)!).Select(p => new PlanToFinishDto(p.Id, p.LandId, p.Name)).ToList();
        if (!SeesSales) return new WorkWaitingDto(0, [], surveyCount, surveyLands, 0, null, 0, plans);

        var ready = allocations.Ready();
        var readyNames = await ready.OrderBy(a => a.CreatedAt).Take(NamesShown).Select(a => db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => s.Name).First()).ToListAsync(ct);
        var late = await allocations.LateAsync(null, ct);
        var worst = late.Count == 0 ? null : await db.Allocations.Where(a => a.Id == late[0].Id).Select(a => db.Subscribers.Where(s => s.Id == a.SubscriberId).Select(s => s.Name).First()).SingleAsync(ct);
        return new WorkWaitingDto(await ready.CountAsync(ct), readyNames, surveyCount, surveyLands, late.Count, worst, late.Count == 0 ? 0 : late[0].Overdue, plans);
    }

    public async Task<IReadOnlyList<SearchHitDto>> SearchAsync(string? search, CancellationToken ct)
    {
        if (search.Clean() is not { Length: >= 2 and <= 100 } text) return [];
        var hits = new List<SearchHitDto>();
        hits.AddRange((await db.LandUnits.Where(l => l.Kind == LandKind.WholeLand && (l.Name.Contains(text) || l.Reference.Contains(text))).OrderBy(l => l.Name).Take(HitsOfAKind)
            .Select(l => new { l.Id, l.Name, l.Reference }).ToListAsync(ct)).Select(l => new SearchHitDto("Estate", l.Id, null, l.Name.Length > 0 ? l.Name : l.Reference, l.Reference, "Estate")));

        var pieces = await register.ToDtosAsync(LandSearch.Matching(db, text).Where(l => l.Kind == LandKind.Allotment).OrderBy(l => l.Reference).Take(HitsOfAKind), ct);
        var parents = pieces.Select(p => p.ParentId!.Value).Distinct().ToList();
        var names = await db.LandUnits.Where(l => parents.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name == "" ? l.Reference : l.Name, ct);
        hits.AddRange(pieces.Select(p => new SearchHitDto("Land", p.Id, p.ParentId, $"{(p.Use == "Farmland" ? "Parcel" : "Plot")} {p.Label}", names[p.ParentId!.Value],
            p.SubscriberName ?? (p.Availability == "Kept" ? "Kept by the estate" : p.Availability ?? ""))));
        if (!SeesSales) return hits;

        var phone = PhoneNumbers.Normalize(text) ?? text;
        hits.AddRange((await db.Subscribers.Where(s => s.Name.Contains(text) || s.Phone.Contains(phone) || s.FileNumber == text).OrderBy(s => s.Name).Take(HitsOfAKind)
            .Select(s => new { s.Id, s.Name, s.Phone }).ToListAsync(ct)).Select(s => new SearchHitDto("Subscriber", s.Id, null, s.Name, s.Phone, "Subscriber")));
        hits.AddRange((await db.Realtors.Where(r => r.Name.Contains(text) || r.Phone.Contains(phone)).OrderBy(r => r.Name).Take(HitsOfAKind)
            .Select(r => new { r.Id, r.Name, r.Phone }).ToListAsync(ct)).Select(r => new SearchHitDto("Realtor", r.Id, null, r.Name, r.Phone, "Realtor")));
        hits.AddRange((await db.Payments.Where(p => p.Reference!.Contains(text)).OrderByDescending(p => p.PaidOn).Take(HitsOfAKind)
            .Select(p => new { p.Id, p.Reference, p.Payer.Name, p.PaidOn, p.Amount }).ToListAsync(ct))
            .Select(p => new SearchHitDto("Payment", p.Id, null, p.Reference!, $"{p.Name}, {p.PaidOn:d MMM yyyy}", $"₦{p.Amount:#,0.##}")));
        return hits;
    }
}
