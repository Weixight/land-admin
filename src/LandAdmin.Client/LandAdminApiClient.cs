using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LandAdmin.Contracts;

namespace LandAdmin.Client;

public sealed class LandAdminApiClient(HttpClient http, ApiSession session)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Auth
    public async Task<AuthResponse> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var auth = await SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/login", new LoginRequest(email, password), authenticated: false, ct: ct);
        session.SignIn(auth);
        return auth;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var auth = await SendAsync<AuthResponse>(HttpMethod.Post, "api/auth/register", request, authenticated: false, ct: ct);
        session.SignIn(auth);
        return auth;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        if (session.Auth is { } auth)
        {
            try { await SendAsync<object?>(HttpMethod.Post, "api/auth/logout", new RefreshRequest(auth.RefreshToken), ct: ct); }
            catch (ApiException) { /* signing out locally is what matters */ }
        }
        session.SignOut();
    }

    public Task<UserProfile> MeAsync(CancellationToken ct = default) => SendAsync<UserProfile>(HttpMethod.Get, "api/me", ct: ct);
    public Task SendPhoneCodeAsync(CancellationToken ct = default) => SendAsync<object?>(HttpMethod.Post, "api/auth/phone/send-code", ct: ct);
    public Task<UserProfile> VerifyPhoneAsync(string code, CancellationToken ct = default) =>
        SendAsync<UserProfile>(HttpMethod.Post, "api/auth/phone/verify", new VerifyPhoneRequest(code), ct: ct);

    // Tenants and workspaces
    public Task<List<TenantDto>> TenantsAsync(string? kind = null, CancellationToken ct = default) =>
        SendAsync<List<TenantDto>>(HttpMethod.Get, kind is null ? "api/tenants" : $"api/tenants?kind={Uri.EscapeDataString(kind)}", authenticated: false, ct: ct);

    public Task<List<WorkspaceDto>> WorkspacesAsync(CancellationToken ct = default) =>
        SendAsync<List<WorkspaceDto>>(HttpMethod.Get, "api/me/workspaces", ct: ct);

    public Task JoinAsync(string tenantSlug, string role, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Post, "api/tenant/join", new JoinTenantRequest(role), tenantSlug: tenantSlug, ct: ct);

    // Tenant administration (current workspace)
    public Task<List<MemberDto>> MembersAsync(CancellationToken ct = default) =>
        SendAsync<List<MemberDto>>(HttpMethod.Get, "api/tenant/members", tenantSlug: RequireTenant(), ct: ct);

    public Task GrantRoleAsync(string email, string role, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Post, "api/tenant/members", new GrantRoleRequest(email, role), tenantSlug: RequireTenant(), ct: ct);

    public Task RevokeRoleAsync(Guid userId, string role, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Delete, $"api/tenant/members/{userId}/roles/{Uri.EscapeDataString(role)}", tenantSlug: RequireTenant(), ct: ct);

    public Task<List<AuditEntryDto>> RecentActivityAsync(int take = 50, CancellationToken ct = default) =>
        SendAsync<List<AuditEntryDto>>(HttpMethod.Get, $"api/tenant/audit?take={take}", tenantSlug: RequireTenant(), ct: ct);

    // Plot sizes of the current workspace. Each change returns the new list.
    public Task<List<PlotSizeDto>> PlotSizesAsync(CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Get, "api/tenant/plot-sizes", tenantSlug: RequireTenant(), ct: ct);

    public Task<List<PlotSizeDto>> AddPlotSizeAsync(SavePlotSizeRequest size, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Post, "api/tenant/plot-sizes", size, tenantSlug: RequireTenant(), ct: ct);

    public Task<List<PlotSizeDto>> UpdatePlotSizeAsync(Guid id, SavePlotSizeRequest size, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Put, $"api/tenant/plot-sizes/{id}", size, tenantSlug: RequireTenant(), ct: ct);

    public Task<List<PlotSizeDto>> MakePlotSizeStandardAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Post, $"api/tenant/plot-sizes/{id}/standard", tenantSlug: RequireTenant(), ct: ct);

    public Task<List<PlotSizeDto>> RemovePlotSizeAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Delete, $"api/tenant/plot-sizes/{id}", tenantSlug: RequireTenant(), ct: ct);

    private string RequireTenant() => session.TenantSlug ?? throw new InvalidOperationException("Choose a workspace first.");

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, bool authenticated = true,
        string? tenantSlug = null, CancellationToken ct = default, bool retried = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        if (authenticated && session.Auth is { } auth)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        if (tenantSlug is not null) request.Headers.Add(TenantHeader.Name, tenantSlug);

        using var response = await http.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && authenticated && !retried && session.AutoRefresh && await TryRefreshAsync(ct))
            return await SendAsync<T>(method, path, body, authenticated, tenantSlug, ct, retried: true);

        if (!response.IsSuccessStatusCode) throw await ToExceptionAsync(response, ct);

        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Accepted || response.Content.Headers.ContentLength == 0)
            return default!;
        return (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;
    }

    /// <summary>Swaps the refresh token for a new pair now. Returns null, and signs out, if the session has ended.</summary>
    public async Task<AuthResponse?> RefreshAsync(CancellationToken ct = default) =>
        await TryRefreshAsync(ct) ? session.Auth : null;

    private async Task<bool> TryRefreshAsync(CancellationToken ct)
    {
        if (session.Auth is not { } auth) return false;
        using var response = await http.PostAsJsonAsync("api/auth/refresh", new RefreshRequest(auth.RefreshToken), Json, ct);
        if (!response.IsSuccessStatusCode)
        {
            session.SignOut();
            return false;
        }
        session.SignIn((await response.Content.ReadFromJsonAsync<AuthResponse>(Json, ct))!);
        return true;
    }

    private static async Task<ApiException> ToExceptionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Problem>(Json, ct);
            if (problem is not null)
            {
                var message = problem.Errors?.Values.SelectMany(v => v).FirstOrDefault() ?? problem.Detail ?? problem.Title;
                return new ApiException(response.StatusCode, message ?? Fallback(response.StatusCode), problem.Errors);
            }
        }
        catch (JsonException) { }
        catch (NotSupportedException) { }

        return new ApiException(response.StatusCode, Fallback(response.StatusCode));
    }

    private static string Fallback(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => "Your email or password is not right, or your session has ended.",
        HttpStatusCode.Forbidden => "You do not have permission to do that here.",
        HttpStatusCode.TooManyRequests => "Too many attempts. Wait a minute and try again.",
        _ => "Something went wrong. Please try again.",
    };

    private sealed record Problem(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}
