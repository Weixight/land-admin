using LandAdmin.Api.Common;
using LandAdmin.Api.Tenancy;
using LandAdmin.Application.Sales;
using LandAdmin.Contracts;
using LandAdmin.Domain.Tenancy;

namespace LandAdmin.Api.Endpoints;

/// <summary>Subscribers, the land allocated to them, and records of what they paid.</summary>
internal static class SalesEndpoints
{
    private static readonly TenantRole[] CanSell = [TenantRole.EstateManager, TenantRole.Administrator];
    private static readonly TenantRole[] CanView = [.. CanSell, TenantRole.Approver];
    private static readonly TenantRole[] AnyStaff = [.. CanView, TenantRole.SurveyOfficer, TenantRole.GisOfficer];

    // Taking a payment off the books is kept from the manager who records them.
    private static readonly TenantRole[] CanVoid = [TenantRole.Approver, TenantRole.Administrator];

    public static void MapSalesEndpoints(this IEndpointRouteBuilder app)
    {
        // A subscriber's own land. They hold no role in the estate: MyLand matches them by their confirmed phone number.
        app.MapGet("/api/me/estates", (MyLand mine, CancellationToken ct) => mine.EstatesAsync(ct)).WithTags("My land").RequireAuthorization();
        app.MapGet("/api/tenant/my-land", async (MyLand mine, CancellationToken ct) => (await mine.GetAsync(ct)).ToHttp())
            .WithTags("My land").RequireAuthorization().RequireTenant();

        var api = app.MapGroup("/api/tenant").WithTags("Subscribers, allocations and payments").RequireAuthorization();

        api.MapGet("/sales/summary", (Guid? landId, Allocations allocations, CancellationToken ct) => allocations.SummaryAsync(landId, ct)).RequireTenant(CanView);

        api.MapGet("/sales/report", (Overview overview, CancellationToken ct) => overview.ReportAsync(ct)).RequireTenant(CanView);
        api.MapGet("/sales/overdue", (Overview overview, CancellationToken ct) => overview.OverdueAsync(ct)).RequireTenant(CanView);

        // For every member of staff. Overview leaves out what survey staff may not see.
        api.MapGet("/work", (Overview overview, CancellationToken ct) => overview.WorkAsync(ct)).RequireTenant(AnyStaff);
        api.MapGet("/search", (string? q, Overview overview, CancellationToken ct) => overview.SearchAsync(q, ct)).RequireTenant(AnyStaff);

        api.MapGet("/subscribers", (string? search, int? skip, int? take, Subscribers subscribers, CancellationToken ct) =>
            subscribers.ListAsync(search, skip, take, ct)).RequireTenant(CanView);
        api.MapPost("/subscribers", async (SaveSubscriberRequest req, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.AddAsync(req, ct)).ToHttp(s => Results.Created($"/api/tenant/subscribers/{s.Id}", s))).RequireTenant(CanSell);
        api.MapGet("/subscribers/{id:guid}", async (Guid id, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPut("/subscribers/{id:guid}", async (Guid id, SaveSubscriberRequest req, Subscribers subscribers, CancellationToken ct) =>
            (await subscribers.UpdateAsync(id, req, ct)).ToHttp()).RequireTenant(CanSell);

        api.MapGet("/allocations", async (string? status, string? search, int? skip, int? take, Allocations allocations, CancellationToken ct) =>
            (await allocations.ListAsync(status, search, skip, take, ct)).ToHttp()).RequireTenant(CanView);
        api.MapGet("/allocations/counts", (Allocations allocations, CancellationToken ct) => allocations.CountsAsync(ct)).RequireTenant(CanView);
        api.MapGet("/allocations/{id:guid}/reminder", async (Guid id, Overview overview, CancellationToken ct) =>
            (await overview.ReminderAsync(id, ct)).ToHttp()).RequireTenant(CanSell);
        api.MapPost("/allocations/{id:guid}/reminder", async (Guid id, Overview overview, CancellationToken ct) =>
            (await overview.RemindAsync(id, ct)).ToHttp()).RequireTenant(CanSell);
        api.MapPost("/allocations", async (CreateAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.ReserveAsync(req, ct)).ToHttp(a => Results.Created($"/api/tenant/allocations/{a.Id}", a))).RequireTenant(CanSell);
        api.MapGet("/allocations/{id:guid}", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.OfAllocationAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/allocations/{id:guid}/allot", async (Guid id, ConfirmAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.AllotAsync(id, req, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/allocations/{id:guid}/cancel", async (Guid id, CancelAllocationRequest req, Allocations allocations, CancellationToken ct) =>
            (await allocations.CancelAsync(id, req, ct)).ToHttp()).RequireTenant(CanView);

        api.MapGet("/payments", async (string? search, string? method, DateOnly? from, DateOnly? to, int? skip, int? take, Payments payments, CancellationToken ct) =>
            (await payments.ListAsync(search, method, from, to, skip, take, ct)).ToHttp()).RequireTenant(CanView);
        api.MapGet("/payments/total", async (string? search, string? method, DateOnly? from, DateOnly? to, Payments payments, CancellationToken ct) =>
            (await payments.TotalAsync(search, method, from, to, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/allocations/{id:guid}/payments", async (Guid id, RecordPaymentRequest req, Payments payments, CancellationToken ct) =>
            (await payments.RecordAsync(id, req, ct)).ToHttp()).RequireTenant(CanSell);
        api.MapGet("/payments/{id:guid}", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.GetAsync(id, ct)).ToHttp()).RequireTenant(CanView);
        api.MapPost("/payments/{id:guid}/void", async (Guid id, VoidPaymentRequest req, Payments payments, CancellationToken ct) =>
            (await payments.VoidAsync(id, req, ct)).ToHttp()).RequireTenant(CanVoid);
        api.MapGet("/payments/{id:guid}/file", async (Guid id, Payments payments, CancellationToken ct) =>
            (await payments.EvidenceAsync(id, ct)).ToHttp(f => f.ToDownload())).RequireTenant(CanView);
    }
}
