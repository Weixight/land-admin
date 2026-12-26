using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SubscribersPaymentsAndPaperPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AdoptedPlanId",
                table: "land_units",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AllocationId",
                table: "land_units",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Block",
                table: "land_units",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "StatedSquareMetres",
                table: "land_units",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Use",
                table: "land_units",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "stored_files",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Length = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stored_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stored_files_AspNetUsers_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stored_files_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subscribers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    ContactPerson = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NextOfKinName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NextOfKinPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    FileNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscribers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subscribers_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "paper_plans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LandUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ImportedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    SurveyorName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SurveyedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    StatedSquareMetres = table.Column<double>(type: "float", nullable: true),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Grid = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Entry = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SquareMetres = table.Column<double>(type: "float", nullable: true),
                    PerimeterMetres = table.Column<double>(type: "float", nullable: true),
                    Misclosure = table.Column<double>(type: "float", nullable: true),
                    Precision = table.Column<double>(type: "float", nullable: true),
                    FitError = table.Column<double>(type: "float", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AdoptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AdoptedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_paper_plans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_paper_plans_AspNetUsers_ImportedByUserId",
                        column: x => x.ImportedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_paper_plans_land_units_LandUnitId",
                        column: x => x.LandUnitId,
                        principalTable: "land_units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_paper_plans_stored_files_FileId",
                        column: x => x.FileId,
                        principalTable: "stored_files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_paper_plans_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubscriberId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileNumber = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    AgreedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AllottedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AllottedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_allocations_subscribers_SubscriberId",
                        column: x => x.SubscriberId,
                        principalTable: "subscribers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_allocations_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "paper_plan_corners",
                columns: table => new
                {
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Easting = table.Column<double>(type: "float", nullable: false),
                    Northing = table.Column<double>(type: "float", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_paper_plan_corners", x => new { x.PlanId, x.Sequence });
                    table.ForeignKey(
                        name: "FK_paper_plan_corners_paper_plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "paper_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "allocation_parcels",
                columns: table => new
                {
                    LandUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocation_parcels", x => new { x.AllocationId, x.LandUnitId });
                    table.ForeignKey(
                        name: "FK_allocation_parcels_allocations_AllocationId",
                        column: x => x.AllocationId,
                        principalTable: "allocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_allocation_parcels_land_units_LandUnitId",
                        column: x => x.LandUnitId,
                        principalTable: "land_units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    payer_name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    payer_phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    payer_email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    payer_relationship = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    payer_bank = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    payer_account_name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReceivedInto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    EvidenceFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VoidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_payments_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_allocations_AllocationId",
                        column: x => x.AllocationId,
                        principalTable: "allocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_stored_files_EvidenceFileId",
                        column: x => x.EvidenceFileId,
                        principalTable: "stored_files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_land_units_AdoptedPlanId",
                table: "land_units",
                column: "AdoptedPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_land_units_AllocationId",
                table: "land_units",
                column: "AllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_allocation_parcels_LandUnitId",
                table: "allocation_parcels",
                column: "LandUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_SubscriberId",
                table: "allocations",
                column: "SubscriberId");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_TenantId_FileNumber",
                table: "allocations",
                columns: new[] { "TenantId", "FileNumber" },
                unique: true,
                filter: "[FileNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_TenantId_Status",
                table: "allocations",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_paper_plans_FileId",
                table: "paper_plans",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_paper_plans_ImportedByUserId",
                table: "paper_plans",
                column: "ImportedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_paper_plans_LandUnitId",
                table: "paper_plans",
                column: "LandUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_paper_plans_TenantId_LandUnitId",
                table: "paper_plans",
                columns: new[] { "TenantId", "LandUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_AllocationId",
                table: "payments",
                column: "AllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_payments_EvidenceFileId",
                table: "payments",
                column: "EvidenceFileId");

            migrationBuilder.CreateIndex(
                name: "IX_payments_RecordedByUserId",
                table: "payments",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TenantId_PaidOn",
                table: "payments",
                columns: new[] { "TenantId", "PaidOn" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_TenantId_Reference",
                table: "payments",
                columns: new[] { "TenantId", "Reference" });

            migrationBuilder.CreateIndex(
                name: "IX_stored_files_TenantId",
                table: "stored_files",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_stored_files_UploadedByUserId",
                table: "stored_files",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_subscribers_TenantId_FileNumber",
                table: "subscribers",
                columns: new[] { "TenantId", "FileNumber" },
                unique: true,
                filter: "[FileNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_subscribers_TenantId_Name",
                table: "subscribers",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_land_units_allocations_AllocationId",
                table: "land_units",
                column: "AllocationId",
                principalTable: "allocations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_land_units_paper_plans_AdoptedPlanId",
                table: "land_units",
                column: "AdoptedPlanId",
                principalTable: "paper_plans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_land_units_allocations_AllocationId",
                table: "land_units");

            migrationBuilder.DropForeignKey(
                name: "FK_land_units_paper_plans_AdoptedPlanId",
                table: "land_units");

            migrationBuilder.DropTable(
                name: "allocation_parcels");

            migrationBuilder.DropTable(
                name: "paper_plan_corners");

            migrationBuilder.DropTable(
                name: "payments");

            migrationBuilder.DropTable(
                name: "paper_plans");

            migrationBuilder.DropTable(
                name: "allocations");

            migrationBuilder.DropTable(
                name: "stored_files");

            migrationBuilder.DropTable(
                name: "subscribers");

            migrationBuilder.DropIndex(
                name: "IX_land_units_AdoptedPlanId",
                table: "land_units");

            migrationBuilder.DropIndex(
                name: "IX_land_units_AllocationId",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "AdoptedPlanId",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "AllocationId",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "Block",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "StatedSquareMetres",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "Use",
                table: "land_units");
        }
    }
}
