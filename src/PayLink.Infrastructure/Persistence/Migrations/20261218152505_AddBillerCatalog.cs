using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PayLink.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBillerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billers",
                columns: table => new
                {
                    biller_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billers", x => x.biller_id);
                });

            migrationBuilder.CreateTable(
                name: "biller_services",
                columns: table => new
                {
                    biller_service_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    biller_id = table.Column<long>(type: "bigint", nullable: false),
                    code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    minimum_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    maximum_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    inquiry_mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_biller_services", x => x.biller_service_id);
                    table.CheckConstraint("CK_biller_services_amount_range", "[minimum_amount] >= 5 AND [maximum_amount] <= 10000 AND [minimum_amount] <= [maximum_amount]");
                    table.ForeignKey(
                        name: "FK_biller_services_billers_biller_id",
                        column: x => x.biller_id,
                        principalTable: "billers",
                        principalColumn: "biller_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "service_input_fields",
                columns: table => new
                {
                    service_input_field_id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    biller_service_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    field_type = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    is_required = table.Column<bool>(type: "bit", nullable: false),
                    display_order = table.Column<int>(type: "int", nullable: false),
                    min_length = table.Column<int>(type: "int", nullable: true),
                    max_length = table.Column<int>(type: "int", nullable: true),
                    validation_pattern = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    is_active = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_input_fields", x => x.service_input_field_id);
                    table.CheckConstraint("CK_service_input_fields_length", "([min_length] IS NULL OR [min_length] >= 0) AND ([max_length] IS NULL OR [max_length] > 0) AND ([min_length] IS NULL OR [max_length] IS NULL OR [min_length] <= [max_length])");
                    table.ForeignKey(
                        name: "FK_service_input_fields_biller_services_biller_service_id",
                        column: x => x.biller_service_id,
                        principalTable: "biller_services",
                        principalColumn: "biller_service_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "billers",
                columns: new[] { "biller_id", "code", "created_at", "description", "is_active", "name", "updated_at" },
                values: new object[,]
                {
                    { 1L, "ELECTROCO", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "Electricity bills", true, "ElectroCo", null },
                    { 2L, "AQUACO", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "Water bills", true, "AquaCo", null },
                    { 3L, "TOPUPNET", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "Mobile top-up", true, "TopUpNet", null }
                });

            migrationBuilder.InsertData(
                table: "biller_services",
                columns: new[] { "biller_service_id", "biller_id", "code", "created_at", "currency", "inquiry_mode", "is_active", "maximum_amount", "minimum_amount", "name", "updated_at" },
                values: new object[,]
                {
                    { 1L, 1L, "ELECTRICITY", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "EGP", "Live", true, 10000m, 5m, "Electricity", null },
                    { 2L, 2L, "WATER", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "EGP", "Live", true, 10000m, 5m, "Water", null },
                    { 3L, 3L, "MOBILE_TOPUP", new DateTime(2026, 12, 18, 0, 0, 0, 0, DateTimeKind.Utc), "EGP", "LocalQuote", true, 10000m, 5m, "Mobile Top-up", null }
                });

            migrationBuilder.InsertData(
                table: "service_input_fields",
                columns: new[] { "service_input_field_id", "biller_service_id", "display_order", "field_type", "is_active", "is_required", "label", "max_length", "min_length", "name", "validation_pattern" },
                values: new object[,]
                {
                    { 1L, 1L, 1, "Text", true, true, "Meter Number", 20, 6, "meter_number", null },
                    { 2L, 2L, 1, "Text", true, true, "Water Account Number", 20, 6, "account_number", null },
                    { 3L, 3L, 1, "Text", true, true, "Mobile Number", 15, 11, "phone_number", null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_biller_services_biller_id_code",
                table: "biller_services",
                columns: new[] { "biller_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billers_code",
                table: "billers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_input_fields_biller_service_id_name",
                table: "service_input_fields",
                columns: new[] { "biller_service_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "service_input_fields");

            migrationBuilder.DropTable(
                name: "biller_services");

            migrationBuilder.DropTable(
                name: "billers");
        }
    }
}
