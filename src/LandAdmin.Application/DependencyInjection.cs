using LandAdmin.Application.Audit;
using LandAdmin.Application.Auth;
using LandAdmin.Application.Common.Tenancy;
using LandAdmin.Application.Files;
using LandAdmin.Application.Land;
using LandAdmin.Application.Sales;
using LandAdmin.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LandAdmin.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use cases. Infrastructure supplies the ports they need; the API supplies ICurrentUser.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());

        services.AddScoped<AuditLog>();
        services.AddScoped<SessionTokens>();
        services.AddScoped<PhoneVerification>();
        services.AddScoped<AuthService>();
        services.AddScoped<TenantDirectory>();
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
        services.AddScoped<MyLand>();
        services.AddScoped<Overview>();
        return services;
    }
}
