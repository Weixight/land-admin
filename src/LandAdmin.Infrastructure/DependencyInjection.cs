using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LandAdmin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("LandAdmin")
            ?? throw new InvalidOperationException("Connection string 'LandAdmin' is not set.");

        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());

        services.AddDbContext<LandAdminDbContext>(o => o
            .UseSqlServer(connectionString, sql => sql.UseNetTopologySuite().EnableRetryOnFailure()));

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<LandAdminDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }
}
