using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using LandAdmin.Application.Common.Interfaces;
using LandAdmin.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.MsSql;

namespace LandAdmin.Api.Tests;

/// <summary>Runs the real API against a throwaway SQL Server 2022 container.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "platform@test.local";
    public const string AdminPassword = "PlatformPass1";

    private readonly MsSqlContainer _db = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public CapturingSmsSender Sms { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:LandAdmin", _db.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-0123456789");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Database:SeedDemoTenants", "true");
        builder.UseSetting("Database:PlatformAdminEmail", AdminEmail);
        builder.UseSetting("Database:PlatformAdminPassword", AdminPassword);
        builder.UseSetting("RateLimits:AuthPerMinute", "10000");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<ISmsSender>();
            s.AddSingleton<ISmsSender>(Sms);
        });
    }

    public Task InitializeAsync() => _db.StartAsync();
    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    /// <summary>Registers a new user with unique details and returns a client signed in as them.</summary>
    public async Task<(HttpClient Client, AuthResponse Auth)> NewUserAsync(string name = "Test User")
    {
        var n = Interlocked.Increment(ref _counter);
        var phone = $"0803{n:D7}";
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(name, $"user{n}-{Guid.NewGuid():N}@test.local", phone, "Password123"));
        res.EnsureSuccessStatusCode();
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    public async Task<HttpClient> PlatformAdminAsync()
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminPassword));
        res.EnsureSuccessStatusCode();
        var auth = (await res.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    /// <summary>A new member of staff with this role in the tenant.</summary>
    public async Task<HttpClient> StaffAsync(string role, string tenant)
    {
        var (client, auth) = await NewUserAsync("Staff " + role);
        var admin = (await PlatformAdminAsync()).InTenant(tenant);
        (await admin.PostAsJsonAsync("/api/tenant/members", new GrantRoleRequest(auth.User.Email, role))).EnsureSuccessStatusCode();
        return client.InTenant(tenant);
    }

    private static int _counter;
}

public sealed class CapturingSmsSender : ISmsSender
{
    public ConcurrentDictionary<string, string> LastMessageTo { get; } = new();

    public Task SendAsync(string phoneNumber, string message, CancellationToken ct)
    {
        LastMessageTo[phoneNumber] = message;
        return Task.CompletedTask;
    }

    public string LastCodeFor(string phoneNumber) =>
        new string(LastMessageTo[phoneNumber].SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

internal static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }

    public static HttpClient InTenant(this HttpClient client, string slug)
    {
        client.DefaultRequestHeaders.Remove(TenantHeader.Name);
        client.DefaultRequestHeaders.Add(TenantHeader.Name, slug);
        return client;
    }
}
