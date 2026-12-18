using LandAdmin.Client;
using LandAdmin.Mobile.Pages;
using LandAdmin.Mobile.Services;
using LandAdmin.Mobile.ViewModels;
using Microsoft.Extensions.Logging;

namespace LandAdmin.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton<ApiSession>();
        builder.Services.AddSingleton<SessionStore>();
        builder.Services.AddHttpClient<LandAdminApiClient>(c =>
        {
            c.BaseAddress = new Uri(AppConfig.ApiBaseUrl);
            c.Timeout = TimeSpan.FromSeconds(30);
        });

        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddTransient<LoginPage>().AddTransient<LoginViewModel>();
        builder.Services.AddTransient<RegisterPage>().AddTransient<RegisterViewModel>();
        builder.Services.AddTransient<VerifyPhonePage>().AddTransient<VerifyPhoneViewModel>();
        builder.Services.AddTransient<HomePage>().AddTransient<HomeViewModel>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
