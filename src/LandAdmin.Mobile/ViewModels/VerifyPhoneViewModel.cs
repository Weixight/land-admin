using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LandAdmin.Client;

namespace LandAdmin.Mobile.ViewModels;

public sealed partial class VerifyPhoneViewModel(LandAdminApiClient api, ApiSession session) : ViewModelBase
{
    [ObservableProperty] private string _code = "";
    [ObservableProperty] private string? _notice;

    public string PhoneNumber => session.Auth?.User.PhoneNumber ?? "your phone";

    [RelayCommand]
    private Task VerifyAsync() => RunAsync(async () =>
    {
        await api.VerifyPhoneAsync(Code.Trim());
        await Shell.Current.GoToAsync("//home");
    });

    [RelayCommand]
    private Task ResendAsync() => RunAsync(async () =>
    {
        await api.SendPhoneCodeAsync();
        Notice = "A new code is on its way.";
    });

    [RelayCommand]
    private Task LaterAsync() => Shell.Current.GoToAsync("//home");
}
