using LandAdmin.Application.Audit;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Application.Common.Models;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Contracts;
using LandAdmin.Domain.Land;
using LandAdmin.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace LandAdmin.Application.Land;

/// <summary>The plot sizes each ministry or estate sets for itself. The mobile and web apps read them from here.</summary>
public sealed class PlotSizes(IApplicationDbContext db, ITenantContext tenant, AuditLog audit)
{
    public async Task<IReadOnlyList<PlotSizeDto>> ListAsync(CancellationToken ct) => ToDtos(await CurrentAsync(ct));

    public Task<Result<IReadOnlyList<PlotSizeDto>>> AddAsync(SavePlotSizeRequest req, CancellationToken ct) =>
        ChangeAsync(t => $"added {Describe(t.AddPlotSize(req.Name, req.WidthFeet, req.DepthFeet, req.SquareMetres))}", ct);

    public Task<Result<IReadOnlyList<PlotSizeDto>>> UpdateAsync(Guid id, SavePlotSizeRequest req, CancellationToken ct) =>
        ChangeAsync(id, (t, size) =>
        {
            var before = Describe(size);
            t.ChangePlotSize(size, req.Name, req.WidthFeet, req.DepthFeet, req.SquareMetres);
            return $"{before} changed to {Describe(size)}";
        }, ct);

    public Task<Result<IReadOnlyList<PlotSizeDto>>> MakeStandardAsync(Guid id, CancellationToken ct) =>
        ChangeAsync(id, (t, size) =>
        {
            t.MakeStandard(size);
            return $"{Describe(size)} made the standard";
        }, ct);

    public Task<Result<IReadOnlyList<PlotSizeDto>>> RemoveAsync(Guid id, CancellationToken ct) =>
        ChangeAsync(id, (t, size) =>
        {
            t.RemovePlotSize(size);
            return $"removed {Describe(size)}";
        }, ct);

    internal Task<Tenant> CurrentAsync(CancellationToken ct) => db.Tenants.SingleAsync(t => t.Id == tenant.TenantId, ct);

    private async Task<Result<IReadOnlyList<PlotSizeDto>>> ChangeAsync(Guid id, Func<Tenant, PlotSize, string> change, CancellationToken ct) =>
        (await CurrentAsync(ct)).PlotSizes.Any(p => p.Id == id)
            ? await ChangeAsync(t => change(t, t.PlotSizes.Single(p => p.Id == id)), ct)
            : Error.NotFound("No such plot size here.");

    /// <param name="change">Makes the change and says what it was, for the audit trail.</param>
    private async Task<Result<IReadOnlyList<PlotSizeDto>>> ChangeAsync(Func<Tenant, string> change, CancellationToken ct)
    {
        var t = await CurrentAsync(ct);
        try
        {
            audit.Record("settings.plot_sizes_changed", "Tenant", t.Id.ToString(), change(t));
        }
        catch (ArgumentException e)
        {
            return Error.Validation("size", e.Message);
        }
        catch (InvalidOperationException e)
        {
            return Error.Conflict(e.Message);
        }
        await db.SaveChangesAsync(ct);
        return new Result<IReadOnlyList<PlotSizeDto>>(ToDtos(t), null);
    }

    private static string Describe(PlotSize p) => $"{p.Name} ({p.SquareMetres:#,0.##} m²)";

    private static List<PlotSizeDto> ToDtos(Tenant t) =>
        t.PlotSizes.OrderByDescending(p => p.Id == t.StandardPlotSizeId).ThenBy(p => p.SquareMetres)
            .Select(p => new PlotSizeDto(p.Id, p.Name, p.WidthFeet, p.DepthFeet, p.SquareMetres, p.Id == t.StandardPlotSizeId)).ToList();
}
