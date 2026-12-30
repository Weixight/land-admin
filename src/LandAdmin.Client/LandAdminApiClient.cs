using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LandAdmin.Contracts;

namespace LandAdmin.Client;

public sealed record DownloadedFile(byte[] Bytes, string ContentType, string Name);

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

    // Setting the company up, and its details
    public Task<SetupStateDto> SetupStateAsync(CancellationToken ct = default) => SendAsync<SetupStateDto>(HttpMethod.Get, "api/setup", authenticated: false, ct: ct);

    public async Task<AuthResponse> SetUpAsync(SetUpRequest request, CancellationToken ct = default)
    {
        var auth = await SendAsync<AuthResponse>(HttpMethod.Post, "api/setup", request, authenticated: false, ct: ct);
        session.SignIn(auth);
        return auth;
    }

    public Task<WorkspaceDto> WorkspaceAsync(CancellationToken ct = default) => GetAsync<WorkspaceDto>("me/workspace", ct);
    public Task<CompanyDto> RenameCompanyAsync(SaveCompanyRequest company, CancellationToken ct = default) => SendAsync<CompanyDto>(HttpMethod.Put, "api/company", company, ct: ct);

    // Its team and its activity log
    public Task<List<MemberDto>> MembersAsync(CancellationToken ct = default) =>
        SendAsync<List<MemberDto>>(HttpMethod.Get, "api/members", ct: ct);

    public Task GrantRoleAsync(string email, string role, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Post, "api/members", new GrantRoleRequest(email, role), ct: ct);

    public Task RevokeRoleAsync(Guid userId, string role, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Delete, $"api/members/{userId}/roles/{Uri.EscapeDataString(role)}", ct: ct);

    public Task<List<AuditEntryDto>> RecentActivityAsync(int take = 50, CancellationToken ct = default) =>
        SendAsync<List<AuditEntryDto>>(HttpMethod.Get, $"api/audit?take={take}", ct: ct);

    // Plot sizes. Each change returns the new list.
    public Task<List<PlotSizeDto>> PlotSizesAsync(CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Get, "api/plot-sizes", ct: ct);

    public Task<List<PlotSizeDto>> AddPlotSizeAsync(SavePlotSizeRequest size, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Post, "api/plot-sizes", size, ct: ct);

    public Task<List<PlotSizeDto>> UpdatePlotSizeAsync(Guid id, SavePlotSizeRequest size, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Put, $"api/plot-sizes/{id}", size, ct: ct);

    public Task<List<PlotSizeDto>> MakePlotSizeStandardAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Post, $"api/plot-sizes/{id}/standard", ct: ct);

    public Task<List<PlotSizeDto>> RemovePlotSizeAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<List<PlotSizeDto>>(HttpMethod.Delete, $"api/plot-sizes/{id}", ct: ct);

    // Land, its map and its layout
    public Task<List<LandDto>> LandsAsync(CancellationToken ct = default) => GetAsync<List<LandDto>>("land", ct);
    public Task<LandDetailDto> LandAsync(Guid id, CancellationToken ct = default) => GetAsync<LandDetailDto>($"land/{id}", ct);
    public Task<LandDto> AddLandAsync(CreateLandRequest land, CancellationToken ct = default) => PostAsync<LandDto>("land", land, ct);
    public Task<LandCornersDto> CornersAsync(Guid landId, CancellationToken ct = default) => GetAsync<LandCornersDto>($"land/{landId}/corners", ct);
    public Task<EstateMapDto> MapAsync(Guid landId, CancellationToken ct = default) => GetAsync<EstateMapDto>($"land/{landId}/map", ct);
    public Task<DividedLandDto> PreviewDivideAsync(Guid landId, DivideLandRequest layout, CancellationToken ct = default) => PostAsync<DividedLandDto>($"land/{landId}/divide/preview", layout, ct);
    public Task<EstateMapDto> DivideAsync(Guid landId, DivideLandRequest layout, CancellationToken ct = default) => PostAsync<EstateMapDto>($"land/{landId}/divide", layout, ct);
    public Task<CutPreviewDto> PreviewCutAsync(Guid landId, CutLandRequest piece, CancellationToken ct = default) => PostAsync<CutPreviewDto>($"land/{landId}/cut/preview", piece, ct);
    public Task<LandDto> CutAsync(Guid landId, CutLandRequest piece, CancellationToken ct = default) => PostAsync<LandDto>($"land/{landId}/cut", piece, ct);

    // Surveys and paper plans
    public Task<List<SurveyRecordDto>> SurveyRecordsAsync(int take = 200, CancellationToken ct = default) => GetAsync<List<SurveyRecordDto>>($"survey-records?take={take}", ct);
    public Task<SurveyDto> SurveyAsync(Guid id, CancellationToken ct = default) => GetAsync<SurveyDto>($"surveys/{id}", ct);
    public Task<SurveyDto> SignSurveyAsync(Guid id, SignSurveyRequest signing, CancellationToken ct = default) => PostAsync<SurveyDto>($"surveys/{id}/sign", signing, ct);
    public Task<SurveyDto> ReturnSurveyAsync(Guid id, string remarks, CancellationToken ct = default) => PostAsync<SurveyDto>($"surveys/{id}/return", new ReturnSurveyRequest(remarks), ct);
    public Task<PlanDto> ImportPlanAsync(Guid landId, ImportPlanRequest plan, CancellationToken ct = default) => PostAsync<PlanDto>($"land/{landId}/plans", plan, ct);
    public Task<PlanDto> PlanAsync(Guid id, CancellationToken ct = default) => GetAsync<PlanDto>($"plans/{id}", ct);
    public Task<PlanDto> DescribePlanAsync(Guid id, PlanTitleDto title, CancellationToken ct = default) => CallAsync<PlanDto>(HttpMethod.Put, $"plans/{id}/title", title, ct);
    public Task<PlanDto> PreviewPlanAsync(Guid id, DigitizePlanRequest boundary, CancellationToken ct = default) => PostAsync<PlanDto>($"plans/{id}/boundary/preview", boundary, ct);
    public Task<PlanDto> DigitizePlanAsync(Guid id, DigitizePlanRequest boundary, CancellationToken ct = default) => CallAsync<PlanDto>(HttpMethod.Put, $"plans/{id}/boundary", boundary, ct);
    public Task<PlanDto> AdoptPlanAsync(Guid id, CancellationToken ct = default) => PostAsync<PlanDto>($"plans/{id}/adopt", null, ct);
    public Task<PlanDto> ReopenPlanAsync(Guid id, CancellationToken ct = default) => PostAsync<PlanDto>($"plans/{id}/reopen", null, ct);
    public Task RemovePlanAsync(Guid id, CancellationToken ct = default) => CallAsync<object?>(HttpMethod.Delete, $"plans/{id}", null, ct);
    public Task<DownloadedFile> PlanFileAsync(Guid id, CancellationToken ct = default) => DownloadAsync($"plans/{id}/file", ct);

    // The whole company at a glance
    public Task<SalesReportDto> SalesReportAsync(CancellationToken ct = default) => GetAsync<SalesReportDto>("sales/report", ct);
    public Task<List<OverdueDto>> OverdueAsync(CancellationToken ct = default) => GetAsync<List<OverdueDto>>("sales/overdue", ct);
    public Task<WorkWaitingDto> WorkAsync(CancellationToken ct = default) => GetAsync<WorkWaitingDto>("work", ct);
    public Task<List<SearchHitDto>> SearchAsync(string text, CancellationToken ct = default) => GetAsync<List<SearchHitDto>>($"search{Query(("q", text))}", ct);

    // Sales
    public Task<SalesSummaryDto> SalesSummaryAsync(Guid? landId = null, CancellationToken ct = default) => GetAsync<SalesSummaryDto>($"sales/summary{Query(("landId", landId?.ToString()))}", ct);
    public Task<List<SubscriberDto>> SubscribersAsync(string? search = null, int take = 50, CancellationToken ct = default) =>
        GetAsync<List<SubscriberDto>>($"subscribers{Query(("search", search), ("take", take.ToString()))}", ct);
    public Task<SubscriberDetailDto> SubscriberAsync(Guid id, CancellationToken ct = default) => GetAsync<SubscriberDetailDto>($"subscribers/{id}", ct);
    public Task<SubscriberDto> AddSubscriberAsync(SaveSubscriberRequest subscriber, CancellationToken ct = default) => PostAsync<SubscriberDto>("subscribers", subscriber, ct);
    public Task<SubscriberDto> ChangeSubscriberAsync(Guid id, SaveSubscriberRequest subscriber, CancellationToken ct = default) => CallAsync<SubscriberDto>(HttpMethod.Put, $"subscribers/{id}", subscriber, ct);
    public Task<List<AllocationDto>> AllocationsAsync(int take = 200, string? status = null, string? search = null, CancellationToken ct = default) =>
        GetAsync<List<AllocationDto>>($"allocations{Query(("status", status), ("search", search), ("take", take.ToString()))}", ct);
    public Task<AllocationCountsDto> AllocationCountsAsync(CancellationToken ct = default) => GetAsync<AllocationCountsDto>("allocations/counts", ct);
    public Task<ReminderDto> ReminderAsync(Guid allocationId, CancellationToken ct = default) => GetAsync<ReminderDto>($"allocations/{allocationId}/reminder", ct);
    public Task<ReminderDto> SendReminderAsync(Guid allocationId, CancellationToken ct = default) => PostAsync<ReminderDto>($"allocations/{allocationId}/reminder", null, ct);
    public Task<AllocationDetailDto> AllocationAsync(Guid id, CancellationToken ct = default) => GetAsync<AllocationDetailDto>($"allocations/{id}", ct);
    public Task<AllocationDto> AllocateAsync(CreateAllocationRequest allocation, CancellationToken ct = default) => PostAsync<AllocationDto>("allocations", allocation, ct);
    public Task<AllocationDto> ConfirmAllocationAsync(Guid id, ConfirmAllocationRequest confirmation, CancellationToken ct = default) => PostAsync<AllocationDto>($"allocations/{id}/allot", confirmation, ct);
    public Task<AllocationDto> CancelAllocationAsync(Guid id, string reason, CancellationToken ct = default) => PostAsync<AllocationDto>($"allocations/{id}/cancel", new CancelAllocationRequest(reason), ct);
    public Task<List<PaymentDto>> PaymentsAsync(string? search = null, string? method = null, DateOnly? from = null, DateOnly? to = null, int take = 50, CancellationToken ct = default) =>
        GetAsync<List<PaymentDto>>($"payments{Query(("search", search), ("method", method), ("from", Day(from)), ("to", Day(to)), ("take", take.ToString()))}", ct);
    public Task<PaymentTotalDto> PaymentTotalAsync(string? search = null, string? method = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        GetAsync<PaymentTotalDto>($"payments/total{Query(("search", search), ("method", method), ("from", Day(from)), ("to", Day(to)))}", ct);
    public Task<PaymentDto> PaymentAsync(Guid id, CancellationToken ct = default) => GetAsync<PaymentDto>($"payments/{id}", ct);
    public Task<PaymentDto> RecordPaymentAsync(Guid allocationId, RecordPaymentRequest payment, CancellationToken ct = default) => PostAsync<PaymentDto>($"allocations/{allocationId}/payments", payment, ct);
    public Task<PaymentDto> VoidPaymentAsync(Guid id, string reason, CancellationToken ct = default) => PostAsync<PaymentDto>($"payments/{id}/void", new VoidPaymentRequest(reason), ct);
    public Task<DownloadedFile> PaymentFileAsync(Guid id, CancellationToken ct = default) => DownloadAsync($"payments/{id}/file", ct);

    // Realtors and their commission
    public Task<List<RealtorDto>> RealtorsAsync(string? search = null, int take = 50, CancellationToken ct = default) =>
        GetAsync<List<RealtorDto>>($"realtors{Query(("search", search), ("take", take.ToString()))}", ct);
    public Task<RealtorDetailDto> RealtorAsync(Guid id, CancellationToken ct = default) => GetAsync<RealtorDetailDto>($"realtors/{id}", ct);
    public Task<RealtorDto> AddRealtorAsync(SaveRealtorRequest realtor, CancellationToken ct = default) => PostAsync<RealtorDto>("realtors", realtor, ct);
    public Task<RealtorDto> ChangeRealtorAsync(Guid id, SaveRealtorRequest realtor, CancellationToken ct = default) => CallAsync<RealtorDto>(HttpMethod.Put, $"realtors/{id}", realtor, ct);
    public Task<PayoutDto> RecordPayoutAsync(Guid realtorId, RecordPayoutRequest payout, CancellationToken ct = default) => PostAsync<PayoutDto>($"realtors/{realtorId}/payouts", payout, ct);
    public Task<PayoutDto> VoidPayoutAsync(Guid id, string reason, CancellationToken ct = default) => PostAsync<PayoutDto>($"payouts/{id}/void", new VoidPaymentRequest(reason), ct);
    public Task<CommissionTermsDto> CommissionTermsAsync(CancellationToken ct = default) => GetAsync<CommissionTermsDto>("commissions/terms", ct);
    public Task<CommissionTermsDto> ChangeCommissionTermsAsync(CommissionTermsDto terms, CancellationToken ct = default) => CallAsync<CommissionTermsDto>(HttpMethod.Put, "commissions/terms", terms, ct);
    public Task<CommissionSummaryDto> CommissionSummaryAsync(CancellationToken ct = default) => GetAsync<CommissionSummaryDto>("commissions/summary", ct);
    public Task<SaleCommissionDto> NameRealtorAsync(Guid allocationId, NameRealtorRequest realtor, CancellationToken ct = default) =>
        CallAsync<SaleCommissionDto>(HttpMethod.Put, $"allocations/{allocationId}/realtor", realtor, ct);
    public Task RemoveRealtorAsync(Guid allocationId, CancellationToken ct = default) => CallAsync<object?>(HttpMethod.Delete, $"allocations/{allocationId}/realtor", null, ct);

    // A subscriber's own land
    public Task<MyLandDto> MyLandAsync(CancellationToken ct = default) => GetAsync<MyLandDto>("my-land", ct);

    /// <summary>Uploads a scan or photo, to be named by its id when importing a plan or recording a payment.</summary>
    public async Task<StoredFileDto> UploadAsync(Stream content, string name, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent { { new StreamContent(content), "file", name } };
        using var request = Request(HttpMethod.Post, "api/files", form);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw await ToExceptionAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<StoredFileDto>(Json, ct))!;
    }

    private async Task<DownloadedFile> DownloadAsync(string path, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Get, "api/" + path, null);
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw await ToExceptionAsync(response, ct);
        var about = response.Content.Headers;
        return new DownloadedFile(await response.Content.ReadAsByteArrayAsync(ct), about.ContentType?.MediaType ?? "application/octet-stream",
            (about.ContentDisposition?.FileNameStar ?? about.ContentDisposition?.FileName)?.Trim('"') ?? "file");
    }

    private Task<T> GetAsync<T>(string path, CancellationToken ct) => CallAsync<T>(HttpMethod.Get, path, null, ct);
    private Task<T> PostAsync<T>(string path, object? body, CancellationToken ct) => CallAsync<T>(HttpMethod.Post, path, body, ct);
    private Task<T> CallAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct) =>
        SendAsync<T>(method, "api/" + path, body, ct: ct);

    private static string? Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string Query(params (string Name, string? Value)[] parts)
    {
        var given = parts.Where(p => !string.IsNullOrWhiteSpace(p.Value)).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}").ToList();
        return given.Count == 0 ? "" : "?" + string.Join('&', given);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, bool authenticated = true,
        CancellationToken ct = default, bool retried = false)
    {
        using var request = Request(method, path, body is null ? null : JsonContent.Create(body, options: Json), authenticated);
        using var response = await http.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && authenticated && !retried && session.AutoRefresh && await TryRefreshAsync(ct))
            return await SendAsync<T>(method, path, body, authenticated, ct, retried: true);

        if (!response.IsSuccessStatusCode) throw await ToExceptionAsync(response, ct);

        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Accepted || response.Content.Headers.ContentLength == 0)
            return default!;
        return (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content, bool authenticated = true)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        if (authenticated && session.Auth is { } auth)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return request;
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
