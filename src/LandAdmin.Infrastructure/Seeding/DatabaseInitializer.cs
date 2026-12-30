using LandAdmin.Domain.Companies;
using LandAdmin.Infrastructure.Identity;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LandAdmin.Infrastructure.Seeding;

public sealed class DatabaseOptions
{
    public bool MigrateOnStartup { get; set; }

    /// <summary>Sets an empty database up as a made-up company with the administrator below. For development only.</summary>
    public bool SeedDemoCompany { get; set; }

    /// <summary>Also gives the made-up company land, subscribers and payments.</summary>
    public bool SeedDemoLand { get; set; }
    public string DemoAdminEmail { get; set; } = "";
    public string DemoAdminPassword { get; set; } = "";
}

public static class DatabaseInitializer
{
    public const string DemoCompany = "Greenfield Estate";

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

        // Only ever into an empty database, so that a real company never gets made-up records.
        if (options.SeedDemoCompany && !await db.Companies.AnyAsync(ct))
        {
            var admin = await DemoAdminAsync(sp.GetRequiredService<UserManager<AppUser>>(), options);
            db.Companies.Add(new Company(DemoCompany, "Greenfield Estate Ltd"));
            db.CompanyMemberships.Add(new CompanyMembership(admin.Id, CompanyRole.Administrator, grantedByUserId: null));
            await db.SaveChangesAsync(ct);
            if (options.SeedDemoLand) await DemoLand.AddAsync(db, admin.Id, ct);
            log.LogInformation("Set up the demo company with the administrator {Email}", options.DemoAdminEmail);
        }
    }

    private static async Task<AppUser> DemoAdminAsync(UserManager<AppUser> users, DatabaseOptions options)
    {
        if (await users.FindByEmailAsync(options.DemoAdminEmail) is { } found) return found;
        var admin = new AppUser { UserName = options.DemoAdminEmail, Email = options.DemoAdminEmail, EmailConfirmed = true, FullName = "Demo administrator" };
        var result = await users.CreateAsync(admin, options.DemoAdminPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not create the demo administrator: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        return admin;
    }
}
