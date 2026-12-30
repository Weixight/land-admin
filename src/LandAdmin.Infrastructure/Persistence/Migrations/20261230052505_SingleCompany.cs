using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SingleCompany : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Until now one database could hold several companies. It keeps the one that is in use. The rest are the
            // government samples that came with the app: they go if they are empty. With two companies in use there is no
            // telling which to keep, so nothing is changed and the message says what to do.
            migrationBuilder.Sql("""
                DECLARE @kept TABLE (Id uniqueidentifier PRIMARY KEY, Name nvarchar(200) NOT NULL);
                INSERT INTO @kept (Id, Name)
                SELECT t.Id, t.Name FROM tenants t
                WHERE t.Kind = N'PrivateEstate'
                   OR EXISTS (SELECT 1 FROM land_units l WHERE l.TenantId = t.Id)
                   OR EXISTS (SELECT 1 FROM subscribers s WHERE s.TenantId = t.Id)
                   OR EXISTS (SELECT 1 FROM stored_files f WHERE f.TenantId = t.Id);

                IF (SELECT COUNT(*) FROM @kept) > 1
                BEGIN
                    DECLARE @names nvarchar(1500) = (SELECT LEFT(STRING_AGG(CAST(Name AS nvarchar(max)), N', '), 1500) FROM @kept);
                    DECLARE @message nvarchar(2048) = CONCAT(N'This database holds more than one company (', @names,
                        N'), and the app now keeps one company in each database. Nothing was changed. Give each company its own database first.');
                    THROW 50001, @message, 1;
                END;

                UPDATE tenants SET ParentStateTenantId = NULL;
                DELETE FROM audit_entries WHERE TenantId IS NOT NULL AND TenantId NOT IN (SELECT Id FROM @kept);
                DELETE FROM tenants WHERE Id NOT IN (SELECT Id FROM @kept);
                """);

            migrationBuilder.CreateTable(
                name: "companies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LegalName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    StandardPlotSizeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OnlyOne = table.Column<byte>(type: "tinyint", nullable: false, defaultValue: (byte)1),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_companies", x => x.Id);
                    table.CheckConstraint("CK_companies_OnlyOne", "[OnlyOne] = 1");
                });

            migrationBuilder.CreateTable(
                name: "company_memberships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    GrantedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_memberships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_memberships_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO companies (Id, Name, LegalName, StandardPlotSizeId, CreatedAt)
                SELECT Id, Name, COALESCE(NULLIF(brand_agency_name, N''), Name), StandardPlotSizeId, CreatedAt FROM tenants;
                """);

            migrationBuilder.Sql("""
                INSERT INTO company_memberships (Id, UserId, Role, GrantedByUserId, CreatedAt)
                SELECT Id, UserId, Role, GrantedByUserId, CreatedAt FROM tenant_memberships;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_allocations_tenants_TenantId",
                table: "allocations");

            migrationBuilder.DropForeignKey(
                name: "FK_boundary_surveys_tenants_TenantId",
                table: "boundary_surveys");

            migrationBuilder.DropForeignKey(
                name: "FK_land_units_tenants_TenantId",
                table: "land_units");

            migrationBuilder.DropForeignKey(
                name: "FK_paper_plans_tenants_TenantId",
                table: "paper_plans");

            migrationBuilder.DropForeignKey(
                name: "FK_payments_tenants_TenantId",
                table: "payments");

            migrationBuilder.DropForeignKey(
                name: "FK_plot_sizes_tenants_TenantId",
                table: "plot_sizes");

            migrationBuilder.DropForeignKey(
                name: "FK_stored_files_tenants_TenantId",
                table: "stored_files");

            migrationBuilder.DropForeignKey(
                name: "FK_subscribers_tenants_TenantId",
                table: "subscribers");

            migrationBuilder.DropTable(
                name: "tenant_memberships");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropIndex(
                name: "IX_subscribers_TenantId_FileNumber",
                table: "subscribers");

            migrationBuilder.DropIndex(
                name: "IX_subscribers_TenantId_Name",
                table: "subscribers");

            migrationBuilder.DropIndex(
                name: "IX_stored_files_TenantId",
                table: "stored_files");

            migrationBuilder.DropIndex(
                name: "IX_payments_TenantId_PaidOn",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TenantId_Reference",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_paper_plans_TenantId_LandUnitId",
                table: "paper_plans");

            migrationBuilder.DropIndex(
                name: "IX_land_units_TenantId_Reference",
                table: "land_units");

            migrationBuilder.DropIndex(
                name: "IX_boundary_surveys_TenantId_LandUnitId",
                table: "boundary_surveys");

            migrationBuilder.DropIndex(
                name: "IX_boundary_surveys_TenantId_Status_SouthLatitude_NorthLatitude",
                table: "boundary_surveys");

            migrationBuilder.DropIndex(
                name: "IX_audit_entries_TenantId_CreatedAt",
                table: "audit_entries");

            migrationBuilder.DropIndex(
                name: "IX_allocations_TenantId_FileNumber",
                table: "allocations");

            migrationBuilder.DropIndex(
                name: "IX_allocations_TenantId_Status",
                table: "allocations");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "subscribers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "stored_files");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "paper_plans");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "boundary_surveys");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "IsPlatformAdmin",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "allocations");

            migrationBuilder.RenameColumn(
                name: "TenantId",
                table: "plot_sizes",
                newName: "CompanyId");

            migrationBuilder.RenameIndex(
                name: "IX_plot_sizes_TenantId_Name",
                table: "plot_sizes",
                newName: "IX_plot_sizes_CompanyId_Name");

            migrationBuilder.CreateIndex(
                name: "IX_subscribers_FileNumber",
                table: "subscribers",
                column: "FileNumber",
                unique: true,
                filter: "[FileNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_subscribers_Name",
                table: "subscribers",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_payments_PaidOn",
                table: "payments",
                column: "PaidOn");

            migrationBuilder.CreateIndex(
                name: "IX_payments_Reference",
                table: "payments",
                column: "Reference");

            migrationBuilder.CreateIndex(
                name: "IX_land_units_Reference",
                table: "land_units",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_boundary_surveys_Status_SouthLatitude_NorthLatitude",
                table: "boundary_surveys",
                columns: new[] { "Status", "SouthLatitude", "NorthLatitude" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_CreatedAt",
                table: "audit_entries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_FileNumber",
                table: "allocations",
                column: "FileNumber",
                unique: true,
                filter: "[FileNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_Status",
                table: "allocations",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_companies_OnlyOne",
                table: "companies",
                column: "OnlyOne",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_memberships_UserId_Role",
                table: "company_memberships",
                columns: new[] { "UserId", "Role" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_plot_sizes_companies_CompanyId",
                table: "plot_sizes",
                column: "CompanyId",
                principalTable: "companies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <summary>There is no way back: which company each record belonged to is no longer known. Restore a backup instead.</summary>
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore a backup to go back to a database that holds several companies.");
    }
}
