using LandAdmin.Application.Common.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LandAdmin.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build migrations.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<LandAdminDbContext>
{
    public LandAdminDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LandAdminDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=LandAdmin;User Id=sa;Password=LandAdmin_Dev1!;TrustServerCertificate=True", o => o.UseNetTopologySuite())
            .Options;
        return new LandAdminDbContext(options, new TenantContext());
    }
}
