using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Web.Infrastructure;
using LandAdmin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LandAdmin.Web.Controllers;

/// <summary>Money the estate has already received. Nothing is charged here.</summary>
[Authorize, Staff(RoleNames.EstateManager, RoleNames.Approver, RoleNames.Administrator), Route("payments")]
public sealed class PaymentsController(LandAdminApiClient api, ApiSession session) : AppController(api, session)
{
    private const int Page = 25, MostShown = 199;

    [HttpGet("{id:guid?}")]
    public async Task<IActionResult> Index(Guid? id, string? search, string? method, DateOnly? from, DateOnly? to, int take = Page)
    {
        take = Math.Clamp(take, Page, MostShown);
        var list = await Api.PaymentsAsync(search, method, from, to, take + 1, Aborted);
        var open = id is null ? list.FirstOrDefault() : list.Find(p => p.Id == id) ?? await Api.PaymentAsync(id.Value, Aborted);
        return View(new PaymentsModel(search, method, from, to, take, await Api.PaymentTotalAsync(search, method, from, to, Aborted), list.Take(take).ToList(), list.Count > take && take < MostShown, open,
            open is null ? null : (await Api.AllocationAsync(open.AllocationId, Aborted)).Allocation));
    }

    /// <summary>A receipt to print or save for the payer.</summary>
    [HttpGet("{id:guid}/receipt")]
    public async Task<IActionResult> Receipt(Guid id)
    {
        var payment = await Api.PaymentAsync(id, Aborted);
        if (payment.VoidedAt is null) return View(new ReceiptModel(payment, (await Api.AllocationAsync(payment.AllocationId, Aborted)).Allocation, Session.Workspace!));
        Flash("A cancelled payment has no receipt.", error: true);
        return RedirectToAction(nameof(Index), new { id });
    }

    [HttpGet("{id:guid}/proof")]
    public async Task<IActionResult> Proof(Guid id) => Shown(await Api.PaymentFileAsync(id, Aborted));

    [HttpPost("{id:guid}/cancel"), Staff(RoleNames.Approver, RoleNames.Administrator)]
    public Task<IActionResult> Cancel(Guid id, string? reason) =>
        DoAsync(() => Api.VoidPaymentAsync(id, reason ?? "", Aborted), "The payment is cancelled. It stays on the record, crossed out.", RedirectToAction(nameof(Index), new { id }));

    [HttpGet("new"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    public async Task<IActionResult> New(Guid? allocation)
    {
        var open = await OwingAsync(allocation);
        if (open.Count == 0)
        {
            Flash("Nobody owes anything now. Allot land first, then record what is paid for it.", error: true);
            return RedirectToAction(nameof(Index));
        }
        return View(new RecordPaymentModel(new PaymentForm { Id = Guid.CreateVersion7(), Allocation = allocation, PaidOn = Display.Today }, open, null));
    }

    [HttpPost("new"), Staff(RoleNames.EstateManager, RoleNames.Administrator)]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<IActionResult> New(PaymentForm form)
    {
        async Task<IActionResult> Again(string error)
        {
            ModelState.Clear();
            return View(new RecordPaymentModel(form, await OwingAsync(form.Allocation), error));
        }

        if (form.Allocation is not { } allocationId) return await Again("Choose what the payment is for.");
        if (form.Who == "Other" && string.IsNullOrWhiteSpace(form.PayerName)) return await Again("Enter the payer's full name.");
        if (Display.ReadMoney(form.Amount) is not { } amount) return await Again("Enter the amount paid.");
        if (form.PaidOn is not { } paidOn) return await Again("Enter the date it was paid.");
        try
        {
            if (form.Proof is { Length: > 0 } proof)
            {
                await using var content = proof.OpenReadStream();
                var stored = await Api.UploadAsync(content, Path.GetFileName(proof.FileName), Aborted);
                (form.ProofId, form.ProofName) = (stored.Id, stored.Name);
            }
            var allocation = (await Api.AllocationAsync(allocationId, Aborted)).Allocation;
            var payer = form.Who == "Other"
                ? new PayerDto(form.PayerName!, form.PayerPhone, null, form.Relationship, form.Bank)
                : new PayerDto(allocation.SubscriberName, allocation.SubscriberPhone, null, "Subscriber", form.Bank);
            var saved = await Api.RecordPaymentAsync(allocationId, new RecordPaymentRequest(form.Id, amount, paidOn, form.Method, form.Reference, payer,
                form.ReceivedInto, form.Note, form.ProofId, form.AllowRepeatedReference, form.AllowOverpayment), Aborted);
            Flash($"Recorded {Display.Naira(saved.Amount)} from {saved.Payer.Name}.");
            return RedirectToAction(nameof(Index), new { id = saved.Id });
        }
        catch (ApiException e) when (e.Status != System.Net.HttpStatusCode.Unauthorized)
        {
            return await Again(e.Message);
        }
    }

    /// <summary>Allocations with a balance, and the one asked for whatever its balance.</summary>
    private async Task<List<AllocationDto>> OwingAsync(Guid? also)
    {
        var owing = (await Api.AllocationsAsync(ct: Aborted)).Where(a => a.Status != "Cancelled" && (a.Balance > 0 || a.Id == also)).ToList();
        if (also is { } id && owing.All(a => a.Id != id)) owing.Add((await Api.AllocationAsync(id, Aborted)).Allocation);
        return owing.OrderBy(a => a.SubscriberName).ToList();
    }
}
