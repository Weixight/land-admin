using LandAdmin.Contracts;

namespace LandAdmin.Client;

/// <summary>Who is signed in and which tenant they are working in. One per signed-in person (per circuit in the portal, per app on a phone).</summary>
public sealed class ApiSession
{
    public AuthResponse? Auth { get; private set; }
    public WorkspaceDto? Workspace { get; private set; }

    public bool IsSignedIn => Auth is not null;
    public string? TenantSlug => Workspace?.Tenant.Slug;

    public event Action? Changed;

    public void SignIn(AuthResponse auth)
    {
        Auth = auth;
        Changed?.Invoke();
    }

    public void SelectWorkspace(WorkspaceDto? workspace)
    {
        Workspace = workspace;
        Changed?.Invoke();
    }

    public void SignOut()
    {
        Auth = null;
        Workspace = null;
        Changed?.Invoke();
    }

    public bool HasRole(string role) => Workspace?.Roles.Contains(role) == true;
}
