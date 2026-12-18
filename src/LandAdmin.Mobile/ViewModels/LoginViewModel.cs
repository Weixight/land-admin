using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LandAdmin.Client;
using LandAdmin.Mobile.Services;

namespace LandAdmin.Mobile.ViewModels;

public sealed partial class LoginViewModel(LandAdminApiClient api, SessionStore store) : ViewModelBase
{
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _password = "";

    /// <summary>Skips the sign-in screen when the phone still holds a session.</summary>
    public async Task TryResumeAsync()
    {
        if (await store.RestoreAsync())
            await Shell.Current.GoToAsync("//home");
    }

    [RelayCommand]
    private Task SignInAsync() => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
        {
            Error = "Enter your email and password.";
            return;
        }
        await api.LoginAsync(Email.Trim(), Password);
        Password = "";
        await Shell.Current.GoToAsync("//home");
    });

    [RelayCommand]
    private Task CreateAccountAsync() => Shell.Current.GoToAsync("register");
}
