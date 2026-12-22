using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Seeding;
using LandAdmin.Application.Common.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Api.Tests;

/// <summary>Checks the database layer itself, below the API: the tenant filter and the cross-tenant write guard.</summary>
[Collection(ApiCollection.Name)]
public sealed class TenantIsolationTests(ApiFactory api)
{
    [Fact]
    public async Task Without_a_tenant_no_tenant_owned_rows_are_visible()
    {
        _ = api.CreateClient(); // starts the host so the database is migrated and seeded
        using (var seedScope = api.Services.CreateScope())
            await SeedMembershipAsync(seedScope.ServiceProvider, DemoData.OyoSlug);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LandAdminDbContext>();

        Assert.Empty(await db.TenantMemberships.ToListAsync());
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_rows()
    {
        _ = api.CreateClient();
        await SeedMembershipAsync(api.Services.CreateScope().ServiceProvider, DemoData.OyoSlug);
        await SeedMembershipAsync(api.Services.CreateScope().ServiceProvider, DemoData.GreenfieldSlug);

        using var scope = api.Services.CreateScope();
        var (db, oyoId) = await InTenantAsync(scope.ServiceProvider, DemoData.OyoSlug);
        var rows = await db.TenantMemberships.ToListAsync();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(oyoId, r.TenantId));
    }

    [Fact]
    public async Task Writing_a_row_into_another_tenant_is_refused()
    {
        _ = api.CreateClient();
        using var scope = api.Services.CreateScope();
        var (db, _) = await InTenantAsync(scope.ServiceProvider, DemoData.OyoSlug);
        var greenfieldId = await db.Tenants.Where(t => t.Slug == DemoData.GreenfieldSlug).Select(t => t.Id).SingleAsync();
        var anyUser = await db.Users.Select(u => u.Id).FirstAsync();

        db.TenantMemberships.Add(new TenantMembership(greenfieldId, anyUser, TenantRole.Approver, null));
        await Assert.ThrowsAsync<CrossTenantWriteException>(() => db.SaveChangesAsync());
    }

    private static async Task<(LandAdminDbContext Db, Guid TenantId)> InTenantAsync(IServiceProvider sp, string slug)
    {
        var db = sp.GetRequiredService<LandAdminDbContext>();
        var id = await db.Tenants.Where(t => t.Slug == slug).Select(t => t.Id).SingleAsync();
        sp.GetRequiredService<TenantContext>().Set(id, slug);
        return (db, id);
    }

    private static async Task SeedMembershipAsync(IServiceProvider sp, string slug)
    {
        var (db, tenantId) = await InTenantAsync(sp, slug);
        var user = new Infrastructure.Identity.AppUser { UserName = $"{Guid.NewGuid():N}@seed.local", Email = $"{Guid.NewGuid():N}@seed.local", FullName = "Seeded" };
        db.Users.Add(user);
        db.TenantMemberships.Add(new TenantMembership(tenantId, user.Id, TenantRole.Citizen, null));
        await db.SaveChangesAsync();
    }
}
