using LandAdmin.Application.Common;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Land;
using LandAdmin.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Sales;

/// <summary>
/// What a subscriber sees of their own land. They are matched by the phone number the estate recorded for them, and
/// only once they have confirmed that number with a code.
/// </summary>
public sealed class MyLand(IApplicationDbContext db, ICurrentUser current, IIdentityService identity, Allocations allocations, EstateMaps maps)
{
    /// <summary>The estates that have this person as a subscriber.</summary>
    public async Task<IReadOnlyList<TenantDto>> EstatesAsync(CancellationToken ct)
    {
        if (await ConfirmedPhoneAsync(ct) is not { } phone) return [];
        var estates = await db.Tenants.AsNoTracking().Where(t => t.IsActive && db.SubscribersInAllTenants.Any(s => s.TenantId == t.Id && s.Phone == phone)).OrderBy(t => t.Name).ToListAsync(ct);
        return estates.Select(t => t.ToDto(null)).ToList();
    }

    public async Task<Result<MyLandDto>> GetAsync(CancellationToken ct)
    {
        if (await ConfirmedPhoneAsync(ct) is not { } phone) return Error.Forbidden("Confirm your phone number first.");
        var people = await db.Subscribers.AsNoTracking().Where(s => s.Phone == phone).OrderBy(s => s.CreatedAt).ToListAsync(ct);
        if (people.Count == 0) return Error.NotFound("This estate has no subscriber with your phone number.");

        var mine = new List<MyAllocationDto>();
        foreach (var allocation in await allocations.HeldByAsync(people.Select(s => s.Id).ToList(), ct))
        {
            var payments = await db.Payments.AsNoTracking().Where(p => p.AllocationId == allocation.Id && p.VoidedAt == null).OrderByDescending(p => p.PaidOn)
                .Select(p => new MyPaymentDto(p.PaidOn, p.Amount, p.Method.ToString(), p.Reference)).ToListAsync(ct);
            var landId = allocation.Parcels[0].LandId;
            var wholeId = await db.LandUnits.Where(l => l.Id == landId).Select(l => l.ParentId!.Value).SingleAsync(ct);
            // Staff notes stay with the staff.
            mine.Add(new MyAllocationDto(allocation with { Remarks = null }, payments, (await maps.GetAsync(wholeId, ct)).Value!));
        }
        return new MyLandDto(people[0].Name, mine);
    }

    private async Task<string?> ConfirmedPhoneAsync(CancellationToken ct) =>
        current.UserId is { } id && await identity.FindByIdAsync(id, ct) is { PhoneConfirmed: true } user ? user.PhoneNumber : null;
}
