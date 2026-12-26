using LandAdmin.Domain.Tenancy;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using LandAdmin.Application.Common.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LandAdmin.Infrastructure.Seeding;

public sealed class DatabaseOptions
{
    public bool MigrateOnStartup { get; set; }
    public bool SeedDemoTenants { get; set; }

    /// <summary>Also fills the demo estate with made-up land, subscribers and payments. For development only.</summary>
    public bool SeedDemoLand { get; set; }
    public string? PlatformAdminEmail { get; set; }
    public string? PlatformAdminPassword { get; set; }
}

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var options = sp.GetRequiredService<IConfiguration>().GetSection("Database").Get<DatabaseOptions>() ?? new();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));
        var db = sp.GetRequiredService<LandAdminDbContext>();

        if (options.MigrateOnStartup)
        {
            log.LogInformation("Applying database migrations");
            await db.Database.MigrateAsync(ct);
        }

        if (options.SeedDemoTenants && !await db.Tenants.AnyAsync(ct))
        {
            var oyo = DemoData.Oyo();
            db.Tenants.AddRange(oyo, DemoData.DemoState(), DemoData.Greenfield(oyo.Id));
            await db.SaveChangesAsync(ct);
            log.LogInformation("Seeded demo tenants");
        }

        if (!string.IsNullOrWhiteSpace(options.PlatformAdminEmail) && !string.IsNullOrWhiteSpace(options.PlatformAdminPassword))
        {
            var users = sp.GetRequiredService<UserManager<AppUser>>();
            if (await users.FindByEmailAsync(options.PlatformAdminEmail) is null)
            {
                var admin = new AppUser
                {
                    UserName = options.PlatformAdminEmail,
                    Email = options.PlatformAdminEmail,
                    EmailConfirmed = true,
                    FullName = "Platform administrator",
                    IsPlatformAdmin = true,
                };
                var result = await users.CreateAsync(admin, options.PlatformAdminPassword);
                if (!result.Succeeded)
                    throw new InvalidOperationException("Could not create the platform admin: " + string.Join("; ", result.Errors.Select(e => e.Description)));
                log.LogInformation("Created platform admin {Email}", options.PlatformAdminEmail);
            }

            if (options.SeedDemoTenants)
                await MakeAdminOfDemoTenantsAsync(services, options.PlatformAdminEmail, ct);
            if (options.SeedDemoTenants && options.SeedDemoLand)
                await DemoLand.AddAsync(services, options.PlatformAdminEmail, ct);
        }
    }

    /// <summary>In development, the platform admin also administers each demo tenant so the portal has something to show.</summary>
    private static async Task MakeAdminOfDemoTenantsAsync(IServiceProvider services, string adminEmail, CancellationToken ct)
    {
        string[] slugs = [DemoData.OyoSlug, DemoData.DemoStateSlug, DemoData.GreenfieldSlug];
        foreach (var slug in slugs)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LandAdminDbContext>();
            var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Slug == slug, ct);
            var admin = await db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == adminEmail.ToUpperInvariant(), ct);
            if (tenant is null || admin is null) continue;

            scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenant.Id, tenant.Slug);
            if (await db.TenantMemberships.AnyAsync(m => m.UserId == admin.Id && m.Role == TenantRole.Administrator, ct)) continue;

            db.TenantMemberships.Add(new TenantMembership(tenant.Id, admin.Id, TenantRole.Administrator, grantedByUserId: null));
            await db.SaveChangesAsync(ct);
        }
    }
}
