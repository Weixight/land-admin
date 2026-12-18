using LandAdmin.Mobile.ViewModels;

namespace LandAdmin.Mobile.Pages;

public partial class VerifyPhonePage : ContentPage
{
    public VerifyPhonePage(VerifyPhoneViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
