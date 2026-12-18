using LandAdmin.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LandAdmin.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build migrations.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<LandAdminDbContext>
{
    public LandAdminDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LandAdminDbContext>()
            .UseNpgsql("Host=localhost;Database=land_admin;Username=postgres;Password=postgres", o => o.UseNetTopologySuite())
            .Options;
        return new LandAdminDbContext(options, new TenantContext());
    }
}
