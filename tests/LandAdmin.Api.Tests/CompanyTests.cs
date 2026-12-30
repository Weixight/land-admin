using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Api.Tests;

/// <summary>One installation belongs to one company: setting it up, its details and its team.</summary>
[Collection(ApiCollection.Name)]
public sealed class CompanyTests(ApiFactory api)
{
    private static SetUpRequest Request(string? code = "right-code", string email = "owner@test.local", string phone = "08020000009", string company = "First Homes", string password = "Password123") =>
        new(company, "First Homes Ltd", "First Owner", email, phone, password, code);

    [Fact]
    public async Task A_new_installation_is_set_up_once_with_the_code()
    {
        using var fresh = api.NewInstallation("right-code");
        var client = fresh.CreateClient();
        Assert.Equal(new SetupStateDto(false, true, null), await client.GetFromJsonAsync<SetupStateDto>("/api/setup"));

        // Nobody signs up before there is a company, and a wrong form leaves nothing behind.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest("Early Bird", "early@test.local", "08020000008", "Password123"))).StatusCode);
        foreach (var bad in new[] { Request("wrong"), Request(null), Request(company: " "), Request(email: "nonsense"), Request(phone: "12"), Request(password: "weak") })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/setup", bad)).StatusCode);
        Assert.False((await client.GetFromJsonAsync<SetupStateDto>("/api/setup"))!.Done);

        // Two people finish at the same moment: one of them gets the company, and the other leaves no account behind.
        var both = await Task.WhenAll(client.PostAsJsonAsync("/api/setup", Request()), client.PostAsJsonAsync("/api/setup", Request(email: "second@test.local", phone: "08020000010", company: "Second Homes")));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], both.Select(r => r.StatusCode).Order());
        var owner = await both.Single(r => r.IsSuccessStatusCode).ReadAsync<AuthResponse>();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/setup", Request(email: "third@test.local", phone: "08020000011"))).StatusCode);
        using (var scope = fresh.Services.CreateScope())
            Assert.Equal(owner.User.Id, (await scope.ServiceProvider.GetRequiredService<LandAdminDbContext>().Users.SingleAsync()).Id);

        client.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        var here = (await client.GetFromJsonAsync<WorkspaceDto>("/api/me/workspace"))!;
        Assert.Equal(["Administrator"], here.Roles);
        Assert.Equal("First Homes Ltd", here.Company.LegalName);
        Assert.Equal(new SetupStateDto(true, false, here.Company.Name), await client.GetFromJsonAsync<SetupStateDto>("/api/setup"));
        Assert.Empty((await client.GetFromJsonAsync<List<LandDto>>("/api/land"))!);
        Assert.Equal("company.set_up", Assert.Single((await client.GetFromJsonAsync<List<AuditEntryDto>>("/api/audit"))!).Action);
    }

    [Fact]
    public async Task Without_a_setup_code_a_live_installation_can_not_be_claimed()
    {
        using var fresh = api.NewInstallation(null);
        var res = await fresh.CreateClient().PostAsJsonAsync("/api/setup", Request(""));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("Setup:Code", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Someone_with_no_role_sees_the_company_but_not_its_records()
    {
        var (client, _) = await api.NewUserAsync();
        var here = (await client.GetFromJsonAsync<WorkspaceDto>("/api/me/workspace"))!;
        Assert.Equal(DatabaseInitializer.DemoCompany, here.Company.Name);
        Assert.Empty(here.Roles);
        foreach (var path in new[] { "land", "members", "audit", "subscribers", "work", "plot-sizes" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/company", new SaveCompanyRequest("Mine now", null))).StatusCode);
    }

    [Fact]
    public async Task Members_of_the_public_cannot_give_themselves_staff_roles()
    {
        var (client, _) = await api.NewUserAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/join", new JoinRequest("Approver"))).StatusCode);
        (await client.PostAsJsonAsync("/api/join", new JoinRequest("Citizen"))).EnsureSuccessStatusCode();
        Assert.Equal(["Citizen"], (await client.GetFromJsonAsync<WorkspaceDto>("/api/me/workspace"))!.Roles);
    }

    [Fact]
    public async Task An_administrator_manages_the_team_and_one_always_remains()
    {
        using var fresh = api.NewInstallation("right-code");
        var admin = fresh.CreateClient();
        var owner = await (await admin.PostAsJsonAsync("/api/setup", Request())).ReadAsync<AuthResponse>();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        var staff = await (await fresh.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest("Estate Manager", "manager@test.local", "08020000012", "Password123"))).ReadAsync<AuthResponse>();

        (await admin.PostAsJsonAsync("/api/members", new GrantRoleRequest(staff.User.Email, "EstateManager"))).EnsureSuccessStatusCode();
        var members = (await admin.GetFromJsonAsync<List<MemberDto>>("/api/members"))!;
        Assert.Equal(2, members.Count);
        Assert.Contains(members, m => m.UserId == staff.User.Id && m.Roles.SequenceEqual(["EstateManager"]));

        var manager = fresh.CreateClient();
        manager.DefaultRequestHeaders.Authorization = new("Bearer", staff.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync("/api/land")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/members", new GrantRoleRequest(staff.User.Email, "Administrator"))).StatusCode);

        // Taking a role away works at once, but the last administrator stays.
        (await admin.DeleteAsync($"/api/members/{staff.User.Id}/roles/EstateManager")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/land")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/members/{owner.User.Id}/roles/Administrator")).StatusCode);

        // Changes to the team are in the activity log. People signing up are not.
        Assert.Equal(["member.role_revoked", "member.role_granted", "company.set_up"], (await admin.GetFromJsonAsync<List<AuditEntryDto>>("/api/audit"))!.Select(a => a.Action));
    }
}
