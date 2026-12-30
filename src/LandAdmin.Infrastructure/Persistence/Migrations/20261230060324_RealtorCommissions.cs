using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LandAdmin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RealtorCommissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CommissionRate",
                table: "companies",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 10m); // what a new company starts with

            migrationBuilder.AddColumn<string>(
                name: "CommissionTiming",
                table: "companies",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "AsPaid");

            migrationBuilder.AddColumn<decimal>(
                name: "CommissionRate",
                table: "allocations",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommissionTiming",
                table: "allocations",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RealtorId",
                table: "allocations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "realtors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Bank = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    AccountNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    AccountName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Rate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realtors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "commission_payouts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RealtorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PaidFrom = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    VoidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VoidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commission_payouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_commission_payouts_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commission_payouts_realtors_RealtorId",
                        column: x => x.RealtorId,
                        principalTable: "realtors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "commission_payout_parts",
                columns: table => new
                {
                    AllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayoutId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commission_payout_parts", x => new { x.PayoutId, x.AllocationId });
                    table.ForeignKey(
                        name: "FK_commission_payout_parts_allocations_AllocationId",
                        column: x => x.AllocationId,
                        principalTable: "allocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_commission_payout_parts_commission_payouts_PayoutId",
                        column: x => x.PayoutId,
                        principalTable: "commission_payouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocations_RealtorId",
                table: "allocations",
                column: "RealtorId");

            migrationBuilder.CreateIndex(
                name: "IX_commission_payout_parts_AllocationId",
                table: "commission_payout_parts",
                column: "AllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_commission_payouts_RealtorId",
                table: "commission_payouts",
                column: "RealtorId");

            migrationBuilder.CreateIndex(
                name: "IX_commission_payouts_RecordedByUserId",
                table: "commission_payouts",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_commission_payouts_Reference",
                table: "commission_payouts",
                column: "Reference");

            migrationBuilder.CreateIndex(
                name: "IX_realtors_Name",
                table: "realtors",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_realtors_Phone_Name",
                table: "realtors",
                columns: new[] { "Phone", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_allocations_realtors_RealtorId",
                table: "allocations",
                column: "RealtorId",
                principalTable: "realtors",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_allocations_realtors_RealtorId",
                table: "allocations");

            migrationBuilder.DropTable(
                name: "commission_payout_parts");

            migrationBuilder.DropTable(
                name: "commission_payouts");

            migrationBuilder.DropTable(
                name: "realtors");

            migrationBuilder.DropIndex(
                name: "IX_allocations_RealtorId",
                table: "allocations");

            migrationBuilder.DropColumn(
                name: "CommissionRate",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "CommissionTiming",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "CommissionRate",
                table: "allocations");

            migrationBuilder.DropColumn(
                name: "CommissionTiming",
                table: "allocations");

            migrationBuilder.DropColumn(
                name: "RealtorId",
                table: "allocations");
        }
    }
}
