using LandAdmin.Mobile.Pages;

namespace LandAdmin.Mobile;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("register", typeof(RegisterPage));
        Routing.RegisterRoute("verify-phone", typeof(VerifyPhonePage));
    }
}
