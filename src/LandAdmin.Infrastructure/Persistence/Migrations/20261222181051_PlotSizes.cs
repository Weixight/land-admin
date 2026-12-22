using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlotSizes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StandardPlotSizeId",
                table: "tenants",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AlterColumn<double>(
                name: "PlotSquareMetres",
                table: "land_units",
                type: "float",
                nullable: true,
                oldClrType: typeof(double),
                oldType: "float");

            migrationBuilder.AddColumn<string>(
                name: "PlotSizeName",
                table: "land_units",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "plot_sizes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    WidthFeet = table.Column<double>(type: "float", nullable: true),
                    DepthFeet = table.Column<double>(type: "float", nullable: true),
                    SquareMetres = table.Column<double>(type: "float", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plot_sizes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_plot_sizes_tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_plot_sizes_TenantId_Name",
                table: "plot_sizes",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            // Every tenant keeps the one size it had, as the standard size on its new list.
            migrationBuilder.Sql("""
                INSERT INTO plot_sizes (Id, Name, WidthFeet, DepthFeet, SquareMetres, TenantId)
                SELECT NEWID(),
                       CASE WHEN ABS(PlotSquareMetres - 668.901888) < 0.000001 THEN N'60 × 120 ft' ELSE CONCAT(FORMAT(PlotSquareMetres, '#,0.##', 'en-US'), N' m²') END,
                       CASE WHEN ABS(PlotSquareMetres - 668.901888) < 0.000001 THEN 60 END,
                       CASE WHEN ABS(PlotSquareMetres - 668.901888) < 0.000001 THEN 120 END,
                       PlotSquareMetres, Id
                FROM tenants;
                """);
            migrationBuilder.Sql("UPDATE t SET StandardPlotSizeId = p.Id FROM tenants t JOIN plot_sizes p ON p.TenantId = t.Id;");

            // Allotments keep the size they were made with; whole lands now follow their tenant's standard size.
            migrationBuilder.Sql("UPDATE land_units SET PlotSquareMetres = NULL WHERE Kind = 'WholeLand';");
            migrationBuilder.Sql("""
                UPDATE land_units
                SET PlotSizeName = CASE WHEN ABS(PlotSquareMetres - 668.901888) < 0.000001 THEN N'60 × 120 ft' ELSE CONCAT(FORMAT(PlotSquareMetres, '#,0.##', 'en-US'), N' m²') END
                WHERE Kind = 'Allotment';
                """);

            migrationBuilder.DropColumn(
                name: "PlotSquareMetres",
                table: "tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plot_sizes");

            migrationBuilder.DropColumn(
                name: "StandardPlotSizeId",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "PlotSizeName",
                table: "land_units");

            migrationBuilder.AddColumn<double>(
                name: "PlotSquareMetres",
                table: "tenants",
                type: "float",
                nullable: false,
                defaultValue: 668.9018880000001);

            migrationBuilder.AlterColumn<double>(
                name: "PlotSquareMetres",
                table: "land_units",
                type: "float",
                nullable: false,
                defaultValue: 0.0,
                oldClrType: typeof(double),
                oldType: "float",
                oldNullable: true);
        }
    }
}
