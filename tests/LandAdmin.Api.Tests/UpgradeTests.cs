using LandAdmin.Domain.Companies;
using LandAdmin.Domain.Sales;
using LandAdmin.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LandAdmin.Api.Tests;

/// <summary>A database made when the app could hold several companies becomes one company's, with its records.</summary>
[Collection(ApiCollection.Name)]
public sealed class UpgradeTests(ApiFactory api)
{
    private const string Before = "EstateMapAndPaymentPlans";
    private static readonly Guid Ministry = Guid.NewGuid(), Estate = Guid.NewGuid(), Size = Guid.NewGuid(), Staff = Guid.NewGuid();

    [Fact]
    public async Task The_company_in_use_keeps_its_records_and_the_empty_samples_go()
    {
        await using var db = await OldDatabaseAsync();
        await db.Database.MigrateAsync();

        var company = await db.Companies.SingleAsync();
        Assert.Equal((Estate, "Old Estate", "Old Estate Ltd", Size), (company.Id, company.Name, company.LegalName, company.StandardPlotSizeId));
        Assert.Equal(Size, Assert.Single(company.PlotSizes).Id);
        Assert.Equal(new CommissionTerms(10, CommissionTiming.AsPaid), company.Commission);
        Assert.Equal((Staff, CompanyRole.EstateManager), await db.CompanyMemberships.Select(m => ValueTuple.Create(m.UserId, m.Role)).SingleAsync());
        Assert.Equal("OLD", (await db.LandUnits.SingleAsync()).Reference);
        Assert.Equal("Old Subscriber", (await db.Subscribers.SingleAsync()).Name);
        Assert.Equal(["land.added", "user.registered"], await db.AuditEntries.Select(a => a.Action).Order().ToListAsync());

        // The database itself refuses a second company.
        db.Companies.Add(new Company("Another"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_companies_in_use_stop_the_upgrade_and_nothing_is_lost()
    {
        await using var db = await OldDatabaseAsync();
        await db.Database.ExecuteSqlAsync($"INSERT INTO land_units (Id, TenantId, Kind, Reference, Name, CreatedAt, PlotSizeName, PlotSquareMetres, Revision) VALUES ({Guid.NewGuid()}, {Ministry}, 'WholeLand', 'MIN', '', SYSUTCDATETIME(), '', 0, 0)");

        var stopped = await Assert.ThrowsAsync<SqlException>(() => db.Database.MigrateAsync());
        Assert.Contains("Old Estate", stopped.Message);
        Assert.Contains("Old Ministry", stopped.Message);
        Assert.Equal(2, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM tenants").SingleAsync());
        Assert.Equal(3, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM audit_entries").SingleAsync());
    }

    private async Task<LandAdminDbContext> OldDatabaseAsync()
    {
        var db = new LandAdminDbContext(new DbContextOptionsBuilder<LandAdminDbContext>().UseSqlServer(api.NewDatabase(), o => o.UseNetTopologySuite()).Options);
        await db.GetService<IMigrator>().MigrateAsync(Before);
        await db.Database.ExecuteSqlAsync($"""
            DECLARE @now datetimeoffset = SYSUTCDATETIME();
            INSERT INTO tenants (Id, Slug, Name, Kind, IsActive, ParentStateTenantId, StandardPlotSizeId, CreatedAt, brand_app_name, brand_agency_name, brand_seal, brand_tagline, brand_primary_color)
            VALUES ({Ministry}, 'ministry', 'Old Ministry', 'StateMinistry', 1, NULL, {Guid.NewGuid()}, @now, 'M', 'Ministry', 'M', '', '#000000'),
                   ({Estate}, 'estate', 'Old Estate', 'PrivateEstate', 1, {Ministry}, {Size}, @now, 'E', 'Old Estate Ltd', 'E', '', '#000000');
            INSERT INTO plot_sizes (Id, TenantId, Name, SquareMetres) VALUES ({Size}, {Estate}, '500', 500), (NEWID(), {Ministry}, '500', 500);
            INSERT INTO AspNetUsers (Id, FullName, KycStatus, IsPlatformAdmin, CreatedAt, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
            VALUES ({Staff}, 'Old Staff', 'NotStarted', 1, @now, 'old', 'OLD', 'old', 'OLD', 1, 0, 0, 1, 0);
            INSERT INTO tenant_memberships (Id, TenantId, UserId, Role, CreatedAt) VALUES (NEWID(), {Ministry}, {Staff}, 'Administrator', @now), (NEWID(), {Estate}, {Staff}, 'EstateManager', @now);
            INSERT INTO land_units (Id, TenantId, Kind, Reference, Name, CreatedAt, PlotSizeName, PlotSquareMetres, Revision) VALUES (NEWID(), {Estate}, 'WholeLand', 'OLD', 'Old Land', @now, '', 0, 0);
            INSERT INTO subscribers (Id, TenantId, Kind, Name, Phone, CreatedAt) VALUES (NEWID(), {Estate}, 'Individual', 'Old Subscriber', '+2348030000000', @now);
            INSERT INTO audit_entries (Id, TenantId, Action, EntityType, CreatedAt) VALUES (NEWID(), {Ministry}, 'member.role_granted', 'User', @now), (NEWID(), {Estate}, 'land.added', 'Land', @now), (NEWID(), NULL, 'user.registered', 'User', @now);
            """);
        return db;
    }
}
