using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>Giving land to a subscriber, and the letter that says so.</summary>
[Authorize, Staff(RoleNames.EstateManager, RoleNames.Administrator)]
public sealed class AllocationsController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    private const int Page = 25, MostShown = 199;

    [HttpGet("allocations"), Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator)]
    public async Task<IActionResult> Index(string? state, string? search, int take = Page)
    {
        take = Math.Clamp(take, Page, MostShown);
        var (counts, list) = (Api.AllocationCountsAsync(Aborted), Api.AllocationsAsync(take + 1, state, search, Aborted));
        return View(new AllocationsModel(state, search, take, await counts, (await list).Take(take).ToList(), (await list).Count > take && take < MostShown));
    }

    /// <summary>Everyone behind on their payment plan.</summary>
    [HttpGet("overdue"), Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator)]
    public async Task<IActionResult> Overdue() => View(await Api.OverdueAsync(Aborted));

    [HttpGet("allocations/{id:guid}/reminder")]
    public async Task<IActionResult> Reminder(Guid id) => PageOrPart("Reminder", new ReminderModel(id, await Api.ReminderAsync(id, Aborted)));

    [HttpPost("allocations/{id:guid}/reminder")]
    public Task<IActionResult> Remind(Guid id) => DoAsync(() => Api.SendReminderAsync(id, Aborted), "The reminder was sent by SMS.", RedirectToAction(nameof(Overdue)));

    [HttpGet("allot")]
    public async Task<IActionResult> Allot(Guid? estate, Guid? plot, Guid? subscriber)
    {
        var estates = await Api.LandsAsync(Aborted);
        if (estates.Count == 0)
        {
            Flash("Add your land first, then set out its plots.", error: true);
            return RedirectToAction("Index", "Home");
        }
        var form = new AllotForm { Estate = estates.Find(e => e.Id == estate)?.Id ?? estates.MaxBy(e => e.AllotmentCount)!.Id, SubscriberId = subscriber };
        if (plot is { } chosen) form.Plots.Add(chosen);
        return await AllotPageAsync(form, 1, null, estates);
    }

    [HttpPost("allot")]
    public async Task<IActionResult> Allot(AllotForm form)
    {
        if (Problem(form) is var (step, problem)) return await AllotPageAsync(form, step, problem);
        var now = 2;
        try
        {
            // What was made before a refusal is kept in the form, so trying again doesn't make it twice.
            form.SubscriberId ??= (await Api.AddSubscriberAsync(new SaveSubscriberRequest(form.Kind, form.Name!, form.Phone!, null, form.Address, null, form.KinName, form.KinPhone), Aborted)).Id;
            now = 1;
            if (form.By == "Area")
            {
                var piece = await Api.CutAsync(form.Estate, new CutLandRequest(new LandSizeDto(form.Quantity!.Value, form.Unit), "Farmland", form.UsedFor), Aborted);
                (form.By, form.Plots) = ("Plots", [piece.Id]);
            }
            now = 3;
            var lands = (await Api.LandAsync(form.Estate, Aborted)).Allotments.Where(a => form.Plots.Contains(a.Id)).ToList();
            var monthly = form.Pay == "Monthly";
            var rate = form.RealtorId is null ? null : Display.ReadRate(form.CommissionRate);
            var made = await Api.AllocateAsync(new CreateAllocationRequest(form.SubscriberId.Value, Share(Display.ReadMoney(form.Price)!.Value, lands), form.AgreedOn, form.FileNumber,
                monthly ? form.Months!.Value : 0, monthly ? Display.ReadMoney(form.FirstPayment) : null, form.RealtorId, rate), Aborted);
            if (form.AllotNow) await Api.ConfirmAllocationAsync(made.Id, new ConfirmAllocationRequest(DespiteBalance: true), Aborted);
            return RedirectToAction(nameof(Show), new { id = made.Id, fresh = true });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return await AllotPageAsync(form, now, e.Message);
        }
    }

    [HttpPost("allot/cut/{estate:guid}")]
    public async Task<IActionResult> PreviewCut(Guid estate, [FromBody] LandSizeDto size) => Json(await Api.PreviewCutAsync(estate, new CutLandRequest(size, "Farmland"), Aborted));

    [HttpGet("allocations/{id:guid}"), Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator)]
    public async Task<IActionResult> Show(Guid id, bool fresh)
    {
        var detail = await Api.AllocationAsync(id, Aborted);
        var estate = detail.Allocation.Parcels[0].EstateId;
        var realtors = Session.CanSell() && detail.Allocation.Status != "Cancelled" ? await Api.RealtorsAsync(take: 200, ct: Aborted) : [];
        return View(new AllocationModel(detail, Session.Workspace!, MapData.Plain(await Api.MapAsync(estate, Aborted), []), fresh,
            realtors.Where(r => r.IsActive || r.Id == detail.Commission?.RealtorId).ToList()));
    }

    /// <summary>Names the realtor for land already sold, changes the rate, or with no realtor chosen takes the name off.</summary>
    [HttpPost("allocations/{id:guid}/realtor")]
    public Task<IActionResult> Realtor(Guid id, Guid? realtor, string? rate)
    {
        var next = RedirectToAction(nameof(Show), new { id });
        if (realtor is not { } chosen) return DoAsync(() => Api.RemoveRealtorAsync(id, Aborted), "This sale has no realtor now.", next);
        if (!string.IsNullOrWhiteSpace(rate) && Display.ReadRate(rate) is null)
        {
            Flash("Enter the commission as a percentage, such as 7.5.", error: true);
            return Task.FromResult<IActionResult>(next);
        }
        return DoAsync(() => Api.NameRealtorAsync(id, new NameRealtorRequest(chosen, Display.ReadRate(rate)), Aborted), "The realtor and commission are saved.", next);
    }

    [HttpPost("allocations/{id:guid}/confirm")]
    public Task<IActionResult> Confirm(Guid id, bool despiteBalance, string? remarks) =>
        DoAsync(() => Api.ConfirmAllocationAsync(id, new ConfirmAllocationRequest(despiteBalance, remarks), Aborted), "The land is now allotted.", RedirectToAction(nameof(Show), new { id }));

    [HttpPost("allocations/{id:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid id, string? reason) =>
        DoAsync(() => Api.CancelAllocationAsync(id, reason ?? "", Aborted), "Cancelled. The land is available again.", RedirectToAction(nameof(Show), new { id }));

    private static (int Step, string Problem)? Problem(AllotForm f)
    {
        if (f.By == "Area" ? f.Quantity is not > 0 : f.Plots.Count == 0) return (1, f.By == "Area" ? "Enter how much land this subscriber takes." : "Choose at least one available plot.");
        if (f.SubscriberId is null && string.IsNullOrWhiteSpace(f.Name)) return (2, "Enter the subscriber's name.");
        if (f.SubscriberId is null && string.IsNullOrWhiteSpace(f.Phone)) return (2, "Enter the subscriber's phone number.");
        if (Display.ReadMoney(f.Price) is not > 0) return (3, "Enter the agreed price.");
        if (f.Pay == "Monthly" && f.Months is not > 0) return (3, "Enter how many monthly payments there will be.");
        if (f.Pay == "Monthly" && Display.ReadMoney(f.FirstPayment) is not >= 0) return (3, "Enter the first payment. It can be zero.");
        if (f.RealtorId is not null && !string.IsNullOrWhiteSpace(f.CommissionRate) && Display.ReadRate(f.CommissionRate) is not (>= 0 and <= 100)) return (3, "Enter the commission as a percentage from 0 to 100.");
        return null;
    }

    /// <summary>Splits one agreed price over the plots by their size. The last one takes the rounding.</summary>
    private static List<ParcelPriceDto> Share(decimal price, IReadOnlyList<LandDto> lands)
    {
        var total = lands.Sum(Display.SizeOf);
        var left = price;
        return lands.Select((l, i) =>
        {
            var part = i == lands.Count - 1 ? left : decimal.Round(price * (decimal)(Display.SizeOf(l) / total));
            left -= part;
            return new ParcelPriceDto(l.Id, part);
        }).ToList();
    }

    private async Task<IActionResult> AllotPageAsync(AllotForm form, int step, string? error, IReadOnlyList<LandDto>? estates = null)
    {
        var detail = await Api.LandAsync(form.Estate, Aborted);
        // A plot someone else took in the meantime can't stay chosen.
        form.Plots.RemoveAll(p => !detail.Allotments.Any(a => a.Id == p && a.Availability == "Available"));
        return View(nameof(Allot), new AllotModel(form, step, error, estates ?? await Api.LandsAsync(Aborted), detail,
            MapData.Of(await Api.MapAsync(form.Estate, Aborted), detail.Allotments), await Api.SubscribersAsync(take: 200, ct: Aborted),
            (await Api.RealtorsAsync(take: 200, ct: Aborted)).Where(r => r.IsActive).ToList(), await Api.CommissionTermsAsync(Aborted)));
    }
}
