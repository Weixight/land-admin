using LandAdmin.Application.Audit;
using LandAdmin.Application.Auth;
using LandAdmin.Application.Files;
using LandAdmin.Application.Land;
using LandAdmin.Application.Sales;
using LandAdmin.Application.Companies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LandAdmin.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use cases. Infrastructure supplies the ports they need; the API supplies ICurrentUser and SetupOptions.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<AuditLog>();
        services.AddScoped<SessionTokens>();
        services.AddScoped<PhoneVerification>();
        services.AddScoped<AuthService>();
        services.AddScoped<CompanyProfile>();
        services.AddScoped<Membership>();
        services.AddScoped<PlotSizes>();
        services.AddScoped<LandRegister>();
        services.AddScoped<Boundaries>();
        services.AddScoped<BoundaryChecks>();
        services.AddScoped<EstateMaps>();
        services.AddScoped<LandSurveys>();
        services.AddScoped<PaperPlans>();
        services.AddScoped<FileStore>();
        services.AddScoped<Subscribers>();
        services.AddScoped<Allocations>();
        services.AddScoped<Payments>();
        services.AddScoped<Realtors>();
        services.AddScoped<Commissions>();
        services.AddScoped<MyLand>();
        services.AddScoped<Overview>();
        return services;
    }
}
