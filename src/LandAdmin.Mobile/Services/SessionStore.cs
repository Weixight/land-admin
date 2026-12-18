using System.Text.Json;
using LandAdmin.Client;
using LandAdmin.Contracts;

namespace LandAdmin.Mobile.Services;

/// <summary>Keeps the sign-in and chosen workspace in the phone's secure storage, so the app reopens signed in.</summary>
public sealed class SessionStore
{
    private const string AuthKey = "auth";
    private const string WorkspaceKey = "workspace";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ApiSession _session;

    public SessionStore(ApiSession session)
    {
        _session = session;
        _session.Changed += () => _ = SaveAsync();
    }

    public async Task<bool> RestoreAsync()
    {
        try
        {
            var auth = await SecureStorage.Default.GetAsync(AuthKey);
            if (auth is null) return false;
            _session.SignIn(JsonSerializer.Deserialize<AuthResponse>(auth, Json)!);

            var workspace = await SecureStorage.Default.GetAsync(WorkspaceKey);
            if (workspace is not null) _session.SelectWorkspace(JsonSerializer.Deserialize<WorkspaceDto>(workspace, Json));
            return true;
        }
        catch (Exception)
        {
            // Secure storage can be wiped by the OS (for example after a backup restore); start signed out.
            SecureStorage.Default.RemoveAll();
            return false;
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            if (_session.Auth is null)
            {
                SecureStorage.Default.RemoveAll();
                return;
            }
            await SecureStorage.Default.SetAsync(AuthKey, JsonSerializer.Serialize(_session.Auth, Json));
            if (_session.Workspace is not null)
                await SecureStorage.Default.SetAsync(WorkspaceKey, JsonSerializer.Serialize(_session.Workspace, Json));
            else
                SecureStorage.Default.Remove(WorkspaceKey);
        }
        catch (Exception)
        {
            // Not being able to persist only means signing in again next time.
        }
    }
}
