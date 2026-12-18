using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LandAdmin.Client;
using LandAdmin.Contracts;
using LandAdmin.Mobile.Services;

namespace LandAdmin.Mobile.ViewModels;

/// <summary>Home with the workspace switch: the state ministry, or a private estate the person buys from.</summary>
public sealed partial class HomeViewModel(LandAdminApiClient api, ApiSession session) : ViewModelBase
{
    public ObservableCollection<WorkspaceDto> Workspaces { get; } = [];
    public ObservableCollection<TenantDto> OtherTenants { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWorkspace), nameof(WorkspaceKind), nameof(RolesText))]
    private WorkspaceDto? _current;

    public string Greeting => $"Welcome, {session.Auth?.User.FullName.Split(' ')[0]}";
    public bool PhoneUnconfirmed => session.Auth?.User.PhoneConfirmed == false;
    public bool HasWorkspace => Current is not null;
    public string WorkspaceKind => Current?.Tenant.Kind == "PrivateEstate" ? "Private estate" : "State ministry";
    public string RolesText => Current is null ? "" : "Your roles here: " + string.Join(", ", Current.Roles);

    [RelayCommand]
    private Task LoadAsync() => RunAsync(LoadCoreAsync);

    private async Task LoadCoreAsync()
    {
        var workspaces = await api.WorkspacesAsync();
        var tenants = await api.TenantsAsync();

        Workspaces.Clear();
        foreach (var w in workspaces) Workspaces.Add(w);

        OtherTenants.Clear();
        foreach (var t in tenants.Where(t => workspaces.All(w => w.Tenant.Id != t.Id))) OtherTenants.Add(t);

        var keep = workspaces.FirstOrDefault(w => w.Tenant.Slug == session.TenantSlug) ?? workspaces.FirstOrDefault();
        Select(keep);
        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(PhoneUnconfirmed));
    }

    [RelayCommand]
    private void Select(WorkspaceDto? workspace)
    {
        Current = workspace;
        session.SelectWorkspace(workspace);
        Branding.Apply(workspace?.Tenant);
    }

    [RelayCommand]
    private Task JoinAsync(TenantDto tenant) => RunAsync(async () =>
    {
        await api.JoinAsync(tenant.Slug, RoleNames.Citizen);
        session.SelectWorkspace(new WorkspaceDto(tenant, [RoleNames.Citizen]));
        await LoadCoreAsync();
    });

    [RelayCommand]
    private Task ConfirmPhoneAsync() => Shell.Current.GoToAsync("verify-phone");

    [RelayCommand]
    private Task SignOutAsync() => RunAsync(async () =>
    {
        await api.LogoutAsync();
        Branding.Apply(null);
        await Shell.Current.GoToAsync("//login");
    });
}
