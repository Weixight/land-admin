namespace LandAdmin.Mobile.Services;

public static class AppConfig
{
    /// <summary>
    /// The API address. The Android emulator reaches the developer's machine at 10.0.2.2.
    /// Release builds will read this from build configuration.
    /// </summary>
    public static string ApiBaseUrl =>
        DeviceInfo.Platform == DevicePlatform.Android ? "http://10.0.2.2:5129/" : "http://localhost:5129/";
}
