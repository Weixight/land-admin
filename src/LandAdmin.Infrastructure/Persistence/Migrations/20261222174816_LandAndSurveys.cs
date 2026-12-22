using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LandAndSurveys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "PlotSquareMetres",
                table: "tenants",
                type: "float",
                nullable: false,
                defaultValue: 668.9018880000001);

            migrationBuilder.CreateTable(
                name: "boundary_surveys",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LandUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CapturedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Grade = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Receiver = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    CorrectionSource = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AntennaHeight = table.Column<double>(type: "float", nullable: true),
                    SquareMetres = table.Column<double>(type: "float", nullable: false),
                    PerimeterMetres = table.Column<double>(type: "float", nullable: false),
                    AreaUncertainty = table.Column<double>(type: "float", nullable: false),
                    Misclosure = table.Column<double>(type: "float", nullable: true),
                    ClosingFix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ClosingAccuracy = table.Column<double>(type: "float", nullable: true),
                    SouthLatitude = table.Column<double>(type: "float", nullable: false),
                    NorthLatitude = table.Column<double>(type: "float", nullable: false),
                    WestLongitude = table.Column<double>(type: "float", nullable: false),
                    EastLongitude = table.Column<double>(type: "float", nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SurveyorName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SurveyorLicence = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_boundary_surveys", x => x.Id);
                    table.ForeignKey(
                        name: "FK_boundary_surveys_AspNetUsers_CapturedByUserId",
                        column: x => x.CapturedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_boundary_surveys_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "land_units",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PlotSquareMetres = table.Column<double>(type: "float", nullable: false),
                    Basis = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Quantity = table.Column<double>(type: "float", nullable: true),
                    AllottedSquareMetres = table.Column<double>(type: "float", nullable: true),
                    SignedSurveyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Revision = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_land_units", x => x.Id);
                    table.ForeignKey(
                        name: "FK_land_units_boundary_surveys_SignedSurveyId",
                        column: x => x.SignedSurveyId,
                        principalTable: "boundary_surveys",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_land_units_land_units_ParentId",
                        column: x => x.ParentId,
                        principalTable: "land_units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_land_units_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "survey_points",
                columns: table => new
                {
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    SurveyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: false),
                    Longitude = table.Column<double>(type: "float", nullable: false),
                    EllipsoidHeight = table.Column<double>(type: "float", nullable: true),
                    HorizontalAccuracy = table.Column<double>(type: "float", nullable: false),
                    Fix = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Satellites = table.Column<int>(type: "int", nullable: false),
                    Hdop = table.Column<double>(type: "float", nullable: true),
                    CorrectionAge = table.Column<double>(type: "float", nullable: true),
                    Readings = table.Column<int>(type: "int", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_survey_points", x => new { x.SurveyId, x.Sequence });
                    table.ForeignKey(
                        name: "FK_survey_points_boundary_surveys_SurveyId",
                        column: x => x.SurveyId,
                        principalTable: "boundary_surveys",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_boundary_surveys_CapturedByUserId",
                table: "boundary_surveys",
                column: "CapturedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_boundary_surveys_LandUnitId",
                table: "boundary_surveys",
                column: "LandUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_boundary_surveys_TenantId_LandUnitId",
                table: "boundary_surveys",
                columns: new[] { "TenantId", "LandUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_boundary_surveys_TenantId_Status_SouthLatitude_NorthLatitude",
                table: "boundary_surveys",
                columns: new[] { "TenantId", "Status", "SouthLatitude", "NorthLatitude" });

            migrationBuilder.CreateIndex(
                name: "IX_land_units_ParentId",
                table: "land_units",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_land_units_SignedSurveyId",
                table: "land_units",
                column: "SignedSurveyId");

            migrationBuilder.CreateIndex(
                name: "IX_land_units_TenantId_Reference",
                table: "land_units",
                columns: new[] { "TenantId", "Reference" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_boundary_surveys_land_units_LandUnitId",
                table: "boundary_surveys",
                column: "LandUnitId",
                principalTable: "land_units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_boundary_surveys_land_units_LandUnitId",
                table: "boundary_surveys");

            migrationBuilder.DropTable(
                name: "survey_points");

            migrationBuilder.DropTable(
                name: "land_units");

            migrationBuilder.DropTable(
                name: "boundary_surveys");

            migrationBuilder.DropColumn(
                name: "PlotSquareMetres",
                table: "tenants");
        }
    }
}
