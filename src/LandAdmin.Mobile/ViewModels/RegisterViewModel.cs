using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LandAdmin.Client;
using LandAdmin.Contracts;

namespace LandAdmin.Mobile.ViewModels;

public sealed partial class RegisterViewModel(LandAdminApiClient api) : ViewModelBase
{
    [ObservableProperty] private string _fullName = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _phoneNumber = "";
    [ObservableProperty] private string _password = "";

    [RelayCommand]
    private Task RegisterAsync() => RunAsync(async () =>
    {
        if (Password.Length < 8)
        {
            Error = "Use a password of at least 8 characters, with a capital letter, a small letter and a number.";
            return;
        }
        await api.RegisterAsync(new RegisterRequest(FullName.Trim(), Email.Trim(), PhoneNumber.Trim(), Password));
        await Shell.Current.GoToAsync("verify-phone");
    });
}
