using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Seeding;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class TenancyTests(ApiFactory api)
{
    [Fact]
    public async Task Demo_tenants_are_listed_with_branding_and_the_estate_names_its_state()
    {
        var tenants = await api.CreateClient().GetFromJsonAsync<List<TenantDto>>("/api/tenants");
        var oyo = Assert.Single(tenants!, t => t.Slug == DemoData.OyoSlug);
        Assert.Equal("OYO LAND", oyo.Branding.AppName);
        var estate = Assert.Single(tenants!, t => t.Slug == DemoData.GreenfieldSlug);
        Assert.Equal("PrivateEstate", estate.Kind);
        Assert.Equal(DemoData.OyoSlug, estate.ParentStateSlug);
    }

    [Fact]
    public async Task Unknown_tenant_header_is_a_404()
    {
        var (client, _) = await api.NewUserAsync();
        var res = await client.InTenant("no-such-tenant").GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task One_account_joins_a_state_and_an_estate_and_sees_both_workspaces()
    {
        var (client, _) = await api.NewUserAsync();
        (await client.InTenant(DemoData.OyoSlug).PostAsJsonAsync("/api/tenant/join", new JoinTenantRequest("Citizen"))).EnsureSuccessStatusCode();
        (await client.InTenant(DemoData.GreenfieldSlug).PostAsJsonAsync("/api/tenant/join", new JoinTenantRequest("Citizen"))).EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Remove(TenantHeader.Name);
        var workspaces = await client.GetFromJsonAsync<List<WorkspaceDto>>("/api/me/workspaces");
        Assert.Equal([DemoData.GreenfieldSlug, DemoData.OyoSlug], workspaces!.Select(w => w.Tenant.Slug).Order());
        Assert.All(workspaces!, w => Assert.Equal(["Citizen"], w.Roles));
    }

    [Fact]
    public async Task Members_of_the_public_cannot_give_themselves_staff_roles()
    {
        var (client, _) = await api.NewUserAsync();
        var res = await client.InTenant(DemoData.OyoSlug).PostAsJsonAsync("/api/tenant/join", new JoinTenantRequest("Approver"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task An_administrator_manages_members_only_in_their_own_tenant()
    {
        // The platform admin creates a new estate with our user as its administrator.
        var (estateAdmin, adminAuth) = await api.NewUserAsync("Estate Admin");
        var platform = await api.PlatformAdminAsync();
        var slug = $"estate-{Guid.NewGuid():N}"[..20];
        var created = await platform.PostAsJsonAsync("/api/tenants", new CreateTenantRequest(slug, "Test Estate", "PrivateEstate",
            new BrandingDto("TEST", null, "Test Estate Ltd", "TE", "Test", "#123456"), DemoData.OyoSlug, adminAuth.User.Email));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // They can grant a staff role in their estate...
        var (_, staff) = await api.NewUserAsync("Estate Manager");
        estateAdmin.InTenant(slug);
        (await estateAdmin.PostAsJsonAsync("/api/tenant/members", new GrantRoleRequest(staff.User.Email, "EstateManager"))).EnsureSuccessStatusCode();
        var members = await estateAdmin.GetFromJsonAsync<List<MemberDto>>("/api/tenant/members");
        Assert.Equal(2, members!.Count);
        Assert.Contains(members, m => m.UserId == staff.User.Id && m.Roles.SequenceEqual(["EstateManager"]));

        // ...but not in the state ministry, and they cannot see its members.
        estateAdmin.InTenant(DemoData.OyoSlug);
        Assert.Equal(HttpStatusCode.Forbidden, (await estateAdmin.GetAsync("/api/tenant/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await estateAdmin.PostAsJsonAsync("/api/tenant/members", new GrantRoleRequest(staff.User.Email, "Approver"))).StatusCode);

        // The last administrator cannot be removed.
        estateAdmin.InTenant(slug);
        var removeLast = await estateAdmin.DeleteAsync($"/api/tenant/members/{adminAuth.User.Id}/roles/Administrator");
        Assert.Equal(HttpStatusCode.Conflict, removeLast.StatusCode);

        // Every change is in the tenant's audit trail.
        var audit = await estateAdmin.GetStringAsync("/api/tenant/audit");
        Assert.Contains("tenant.created", audit);
        Assert.Contains("member.role_granted", audit);
    }

    [Fact]
    public async Task Only_a_platform_admin_creates_tenants()
    {
        var (client, user) = await api.NewUserAsync();
        var res = await client.PostAsJsonAsync("/api/tenants", new CreateTenantRequest("rogue-estate", "Rogue", "PrivateEstate",
            new BrandingDto("R", null, "R", "R", "R", "#000000"), null, user.User.Email));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Tenant_scoped_calls_need_the_tenant_header()
    {
        var (client, _) = await api.NewUserAsync();
        var res = await client.PostAsJsonAsync("/api/tenant/join", new JoinTenantRequest("Citizen"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }
}
