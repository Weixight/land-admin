using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EstateMapAndPaymentPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Outline",
                table: "land_units",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OutlineGrid",
                table: "land_units",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FirstPayment",
                table: "allocations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "Months",
                table: "allocations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Allocations made before payment plans owe the whole price on the day they were agreed.
            migrationBuilder.Sql("UPDATE [allocations] SET [FirstPayment] = [Price]");

            migrationBuilder.CreateIndex(
                name: "IX_subscribers_Phone",
                table: "subscribers",
                column: "Phone");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_subscribers_Phone",
                table: "subscribers");

            migrationBuilder.DropColumn(
                name: "Outline",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "OutlineGrid",
                table: "land_units");

            migrationBuilder.DropColumn(
                name: "FirstPayment",
                table: "allocations");

            migrationBuilder.DropColumn(
                name: "Months",
                table: "allocations");
        }
    }
}
