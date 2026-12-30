using LandAdmin.Api.Common;
using LandAdmin.Api.Access;
using LandAdmin.Application.Sales;
using LandAdmin.Contracts;
using LandAdmin.Domain.Companies;

namespace LandAdmin.Api.Endpoints;

/// <summary>Subscribers, the land allocated to them, and records of what they paid.</summary>
internal static class SalesEndpoints
{
    private static readonly CompanyRole[] CanSell = [CompanyRole.EstateManager, CompanyRole.Administrator];
    private static readonly CompanyRole[] CanView = [.. CanSell, CompanyRole.Approver];
    private static readonly CompanyRole[] AnyStaff = [.. CanView, CompanyRole.SurveyOfficer, CompanyRole.GisOfficer];

    // Taking a payment off the books is kept from the manager who records them.
    private static readonly CompanyRole[] CanVoid = [CompanyRole.Approver, CompanyRole.Administrator];

    public static void MapSalesEndpoints(this IEndpointRouteBuilder app)
    {
        // A subscriber's own land. They hold no role in the company: MyLand matches them by their confirmed phone number.
        app.MapGet("/api/my-land", async (MyLand mine, CancellationToken ct) => (await mine.GetAsync(ct)).ToHttp())
            .WithTags("My land").RequireAuthorization();

        var api = app.MapGroup("/api").WithTags("Subscribers, allocations and payments").RequireAuthorization();

        api.MapGet("/sales/summary", (Guid? landId, Allocations allocations, CancellationToken ct) => allocations.SummaryAsync(landId, ct)).RequireRole(CanView);

        api.MapGet("/sales/report", (Overview overview, CancellationToken ct) => overview.ReportAsync(ct)).RequireRole(CanView);
        api.MapGet("/sales/overdue", (Overview overview, CancellationToken ct) => overview.OverdueAsync(ct)).RequireRole(CanView);

        // For every member of staff. Overview leaves out what survey staff may not see.
        api.MapGet("/work", (Overview overview, CancellationToken ct) => overview.WorkAsync(ct)).RequireRole(AnyStaff);
        api.MapGet("/search", (string? q, Overview overview, CancellationToken ct) => overview.SearchAsync(q, ct)).RequireRole(AnyStaff);

        api.MapGet("/subscribers", (string? search, int? skip, int? take, Subscribers subscribers, CancellationToken ct) =>
            subscribers.ListAsync(search, skip, take, ct)).RequireRole(CanView);
        api.MapPost("/subscribers", async (SaveSubscriberRequest req, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.AddAsync(req, ct)).ToHttp(s => Results.Created($"/api/subscribers/{s.Id}", s))).RequireRole(CanSell);
        api.MapGet("/subscribers/{id:guid}", async (Guid id, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPut("/subscribers/{id:guid}", async (Guid id, SaveSubscriberRequest req, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.UpdateAsync(id, req, ct)).ToHttp()).RequireRole(CanSell);

        api.MapGet("/allocations", async (string? status, string? search, int? skip, int? take, Allocations allocations, CancellationToken ct) =>
            (await allocations.ListAsync(status, search, skip, take, ct)).ToHttp()).RequireRole(CanView);
        api.MapGet("/allocations/counts", (Allocations allocations, CancellationToken ct) => allocations.CountsAsync(ct)).RequireRole(CanView);
        api.MapGet("/allocations/{id:guid}/reminder", async (Guid id, Overview overview, CancellationToken ct) =>
            (await overview.ReminderAsync(id, ct)).ToHttp()).RequireRole(CanSell);
        api.MapPost("/allocations/{id:guid}/reminder", async (Guid id, Overview overview, CancellationToken ct) =>
            (await overview.RemindAsync(id, ct)).ToHttp()).RequireRole(CanSell);
        api.MapPost("/allocations", async (CreateAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.ReserveAsync(req, ct)).ToHttp(a => Results.Created($"/api/allocations/{a.Id}", a))).RequireRole(CanSell);
        api.MapGet("/allocations/{id:guid}", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.OfAllocationAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/allocations/{id:guid}/allot", async (Guid id, ConfirmAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.AllotAsync(id, req, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/allocations/{id:guid}/cancel", async (Guid id, CancelAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.CancelAsync(id, req, ct)).ToHttp()).RequireRole(CanView);

        api.MapGet("/commissions/terms", (Commissions commissions, CancellationToken ct) => commissions.TermsAsync(ct)).RequireRole(CanView);
        api.MapPut("/commissions/terms", async (CommissionTermsDto req, Commissions commissions, CancellationToken ct) =>
            (await commissions.ChangeTermsAsync(req, ct)).ToHttp()).RequireRole(CompanyRole.Administrator);
        api.MapGet("/commissions/summary", (Commissions commissions, CancellationToken ct) => commissions.SummaryAsync(ct)).RequireRole(CanView);
        api.MapPut("/allocations/{id:guid}/realtor", async (Guid id, NameRealtorRequest req, Commissions commissions, CancellationToken ct) =>
            (await commissions.NameRealtorAsync(id, req, ct)).ToHttp()).RequireRole(CanSell);
        api.MapDelete("/allocations/{id:guid}/realtor", async (Guid id, Commissions commissions, CancellationToken ct) =>
            (await commissions.RemoveRealtorAsync(id, ct)).ToHttp(Results.NoContent())).RequireRole(CanSell);

        api.MapGet("/realtors", (string? search, int? skip, int? take, Realtors realtors, CancellationToken ct) =>
            realtors.ListAsync(search, skip, take, ct)).RequireRole(CanView);
        api.MapPost("/realtors", async (SaveRealtorRequest req, Realtors realtors, CancellationToken ct) =>
            (await realtors.AddAsync(req, ct)).ToHttp(r => Results.Created($"/api/realtors/{r.Id}", r))).RequireRole(CanSell);
        api.MapGet("/realtors/{id:guid}", async (Guid id, Realtors realtors, CancellationToken ct) =>
            (await realtors.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPut("/realtors/{id:guid}", async (Guid id, SaveRealtorRequest req, Realtors realtors, CancellationToken ct) =>
            (await realtors.UpdateAsync(id, req, ct)).ToHttp()).RequireRole(CanSell);
        api.MapPost("/realtors/{id:guid}/payouts", async (Guid id, RecordPayoutRequest req, Commissions commissions, CancellationToken ct) =>
            (await commissions.RecordPayoutAsync(id, req, ct)).ToHttp()).RequireRole(CanSell);
        api.MapPost("/payouts/{id:guid}/void", async (Guid id, VoidPaymentRequest req, Commissions commissions, CancellationToken ct) =>
            (await commissions.VoidPayoutAsync(id, req, ct)).ToHttp()).RequireRole(CanVoid);

        api.MapGet("/payments", async (string? search, string? method, DateOnly? from, DateOnly? to, int? skip, int? take, Payments payments, CancellationToken ct) =>
            (await payments.ListAsync(search, method, from, to, skip, take, ct)).ToHttp()).RequireRole(CanView);
        api.MapGet("/payments/total", async (string? search, string? method, DateOnly? from, DateOnly? to, Payments payments, CancellationToken ct) =>
            (await payments.TotalAsync(search, method, from, to, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/allocations/{id:guid}/payments", async (Guid id, RecordPaymentRequest req, Payments payments, CancellationToken ct) =>
            (await payments.RecordAsync(id, req, ct)).ToHttp()).RequireRole(CanSell);
        api.MapGet("/payments/{id:guid}", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.GetAsync(id, ct)).ToHttp()).RequireRole(CanView);
        api.MapPost("/payments/{id:guid}/void", async (Guid id, VoidPaymentRequest req, Payments payments, CancellationToken ct) =>
            (await payments.VoidAsync(id, req, ct)).ToHttp()).RequireRole(CanVoid);
        api.MapGet("/payments/{id:guid}/file", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.EvidenceAsync(id, ct)).ToHttp(f => f.ToDownload())).RequireRole(CanView);
    }
}
