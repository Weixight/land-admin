using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>The people who bring buyers, what they have earned, and records of what they were paid.</summary>
[Authorize, Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator), Route("realtors")]
public sealed class RealtorsController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    private const int ListSize = 50;

    [HttpGet("{id:guid?}")]
    public async Task<IActionResult> Index(Guid? id, string? search)
    {
        var list = await Api.RealtorsAsync(search, ListSize + 1, Aborted);
        id ??= list.FirstOrDefault()?.Id;
        return View(new RealtorsModel(search, list.Take(ListSize).ToList(), list.Count > ListSize, id is { } open ? await Api.RealtorAsync(open, Aborted) : null,
            await Api.CommissionSummaryAsync(Aborted), await Api.CommissionTermsAsync(Aborted)));
    }

    [HttpGet("new"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public Task<IActionResult> New() => EditPageAsync(new RealtorForm());

    [HttpGet("{id:guid}/edit"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Edit(Guid id) => await EditPageAsync(RealtorForm.Of((await Api.RealtorAsync(id, Aborted)).Realtor));

    [HttpPost("save"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Save(RealtorForm form)
    {
        var rate = Display.ReadRate(form.Rate);
        if (rate is null && !string.IsNullOrWhiteSpace(form.Rate)) return await EditPageAsync(form, "Enter the commission as a percentage, such as 7.5.");
        try
        {
            var saved = form.Id is { } id ? await Api.ChangeRealtorAsync(id, form.ToRequest(rate), Aborted) : await Api.AddRealtorAsync(form.ToRequest(rate), Aborted);
            Flash($"{saved.Name} is saved.");
            return RedirectToAction(nameof(Index), new { id = saved.Id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return await EditPageAsync(form, e.Message);
        }
    }

    /// <summary>The company's usual commission.</summary>
    [HttpGet("terms"), Staff(RoleNames.Administrator)]
    public async Task<IActionResult> Terms()
    {
        var now = await Api.CommissionTermsAsync(Aborted);
        return View(new TermsModel(new TermsForm { Rate = FormattableString.Invariant($"{now.Rate:0.##}"), Timing = now.Timing }, null));
    }

    [HttpPost("terms"), Staff(RoleNames.Administrator)]
    public async Task<IActionResult> Terms(TermsForm form)
    {
        if (Display.ReadRate(form.Rate) is not { } rate) return View(new TermsModel(form, "Enter the commission as a percentage, such as 7.5."));
        try
        {
            await Api.ChangeCommissionTermsAsync(new CommissionTermsDto(rate, form.Timing), Aborted);
            Flash("The usual commission is saved. It applies to new sales.");
            return RedirectToAction(nameof(Index));
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return View(new TermsModel(form, e.Message));
        }
    }

    [HttpGet("{id:guid}/pay"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Pay(Guid id)
    {
        var detail = await Api.RealtorAsync(id, Aborted);
        if (detail.Sales.All(s => s.Allocation.Status == "Cancelled"))
        {
            Flash($"{detail.Realtor.Name} has no sales to be paid for yet.", error: true);
            return RedirectToAction(nameof(Index), new { id });
        }
        // Everything that is owed is filled in, which is the usual case.
        return View(new PayoutModel(new PayoutForm
        {
            Id = Guid.CreateVersion7(), PaidOn = Display.Today,
            Parts = detail.Sales.Where(s => s.Commission.Owed > 0).Select(s => new PayoutPartForm { Sale = s.Allocation.Id, Amount = Display.Naira(s.Commission.Owed)[1..] }).ToList(),
        }, detail, null));
    }

    [HttpPost("{id:guid}/pay"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> Pay([FromRoute] Guid id, PayoutForm form) // the form has an Id of its own
    {
        async Task<IActionResult> Again(string error)
        {
            ModelState.Clear();
            return View(new PayoutModel(form, await Api.RealtorAsync(id, Aborted), error));
        }

        var parts = new List<PayoutPartRequest>();
        foreach (var part in form.Parts.Where(p => !string.IsNullOrWhiteSpace(p.Amount)))
        {
            if (Display.ReadMoney(part.Amount) is not { } amount) return await Again($"“{part.Amount}” is not an amount.");
            if (amount != 0) parts.Add(new PayoutPartRequest(part.Sale, amount));
        }
        if (parts.Count == 0) return await Again("Enter how much was paid for at least one sale.");
        if (form.PaidOn is not { } paidOn) return await Again("Enter the date it was paid.");
        try
        {
            var saved = await Api.RecordPayoutAsync(id, new RecordPayoutRequest(form.Id, parts, paidOn, form.Method, form.Reference, form.PaidFrom, form.Note,
                form.AllowRepeatedReference, form.AllowMoreThanOwed), Aborted);
            Flash($"Recorded {Display.Naira(saved.Amount)} of commission.");
            return RedirectToAction(nameof(Index), new { id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return await Again(e.Message);
        }
    }

    [HttpPost("{id:guid}/payouts/{payout:guid}/cancel"), Staff(RoleNames.Approver, RoleNames.Administrator)]
    public Task<IActionResult> CancelPayout(Guid id, Guid payout, string? reason) =>
        DoAsync(() => Api.VoidPayoutAsync(payout, reason ?? "", Aborted), "The payout is cancelled. It stays on the record, crossed out.", RedirectToAction(nameof(Index), new { id }));

    private async Task<IActionResult> EditPageAsync(RealtorForm form, string? error = null)
    {
        ModelState.Clear();
        return View("Edit", new EditRealtorModel(form, await Api.CommissionTermsAsync(Aborted), error));
    }
}
