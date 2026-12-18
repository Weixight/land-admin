using LandAdmin.Mobile.ViewModels;

namespace LandAdmin.Mobile.Pages;

public partial class LoginPage : ContentPage
{
    private readonly LoginViewModel _vm;
    private bool _resumed;

    public LoginPage(LoginViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_resumed) return;
        _resumed = true;
        await _vm.TryResumeAsync();
    }
}
