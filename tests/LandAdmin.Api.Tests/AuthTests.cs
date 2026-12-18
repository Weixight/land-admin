using System.Net;
using System.Net.Http.Json;
using LandAdmin.Contracts;

namespace LandAdmin.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class AuthTests(ApiFactory api)
{
    [Fact]
    public async Task Register_then_login_returns_tokens_and_profile()
    {
        var (client, registered) = await api.NewUserAsync("Adebayo Ogunleye");
        Assert.False(string.IsNullOrEmpty(registered.AccessToken));
        Assert.StartsWith("+234803", registered.User.PhoneNumber);
        Assert.False(registered.User.PhoneConfirmed);

        var me = await client.GetFromJsonAsync<UserProfile>("/api/me");
        Assert.Equal("Adebayo Ogunleye", me!.FullName);

        var login = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(registered.User.Email, "Password123"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_and_account_locks_after_five_tries()
    {
        var (_, user) = await api.NewUserAsync();
        var anon = api.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            var bad = await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.User.Email, "wrong-password"));
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        }

        var locked = await anon.PostAsJsonAsync("/api/auth/login", new LoginRequest(user.User.Email, "Password123"));
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
    }

    [Fact]
    public async Task Duplicate_phone_number_is_refused()
    {
        var (_, first) = await api.NewUserAsync();
        var res = await api.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Someone Else", "else@test.local", first.User.PhoneNumber!, "Password123"));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reuse_revokes_the_family()
    {
        var (_, user) = await api.NewUserAsync();
        var anon = api.CreateClient();

        var first = await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(user.RefreshToken));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var rotated = (await first.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.NotEqual(user.RefreshToken, rotated.RefreshToken);

        // Replaying the old token looks like theft: it fails, and so does the new one afterwards.
        var replay = await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(user.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        var afterReplay = await anon.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(rotated.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Phone_is_confirmed_with_the_code_sent_by_sms()
    {
        var (client, user) = await api.NewUserAsync();
        var phone = user.User.PhoneNumber!;

        var wrong = await client.PostAsJsonAsync("/api/auth/phone/verify", new VerifyPhoneRequest("000000x"));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var ok = await client.PostAsJsonAsync("/api/auth/phone/verify", new VerifyPhoneRequest(api.Sms.LastCodeFor(phone)));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.True((await ok.Content.ReadFromJsonAsync<UserProfile>())!.PhoneConfirmed);
    }

    [Fact]
    public async Task Protected_endpoints_need_a_token()
    {
        var res = await api.CreateClient().GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
