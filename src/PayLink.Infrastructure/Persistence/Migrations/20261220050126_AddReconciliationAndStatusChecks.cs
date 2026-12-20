using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReconciliationAndStatusChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "next_status_check_at",
                table: "payments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "status_checks",
                table: "payments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "reconciliation_runs",
                columns: table => new
                {
                    run_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    biller_code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    report_date = table.Column<DateTime>(type: "date", nullable: false),
                    run_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    checked_count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reconciliation_runs", x => x.run_id);
                });

            migrationBuilder.CreateTable(
                name: "reconciliation_differences",
                columns: table => new
                {
                    difference_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    run_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    reference = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    local_status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    local_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    biller_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    note = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    review_status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reconciliation_differences", x => x.difference_id);
                    table.ForeignKey(
                        name: "FK_reconciliation_differences_reconciliation_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "reconciliation_runs",
                        principalColumn: "run_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payments_status_next_status_check_at",
                table: "payments",
                columns: new[] { "status", "next_status_check_at" });

            migrationBuilder.CreateIndex(
                name: "IX_reconciliation_differences_reference",
                table: "reconciliation_differences",
                column: "reference");

            migrationBuilder.CreateIndex(
                name: "IX_reconciliation_differences_run_id",
                table: "reconciliation_differences",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "IX_reconciliation_runs_biller_code_report_date",
                table: "reconciliation_runs",
                columns: new[] { "biller_code", "report_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reconciliation_differences");

            migrationBuilder.DropTable(
                name: "reconciliation_runs");

            migrationBuilder.DropIndex(
                name: "IX_payments_status_next_status_check_at",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "next_status_check_at",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "status_checks",
                table: "payments");
        }
    }
}
