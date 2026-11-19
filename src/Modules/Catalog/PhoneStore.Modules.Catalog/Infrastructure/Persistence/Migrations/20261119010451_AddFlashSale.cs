using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PhoneStore.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFlashSale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "flash_sale_items",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ProductVariantId = table.Column<long>(type: "bigint", nullable: false),
                    SlotHour = table.Column<int>(type: "integer", nullable: false),
                    FlashPrice = table.Column<long>(type: "bigint", nullable: false),
                    Quota = table.Column<int>(type: "integer", nullable: false),
                    PerUserLimit = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flash_sale_items", x => x.Id);
                    table.CheckConstraint("ck_flash_sale_items_limit", "\"PerUserLimit\" > 0");
                    table.CheckConstraint("ck_flash_sale_items_price", "\"FlashPrice\" >= 0");
                    table.CheckConstraint("ck_flash_sale_items_quota", "\"Quota\" > 0");
                    table.CheckConstraint("ck_flash_sale_items_slot", "\"SlotHour\" IN (0, 9, 12, 15, 18, 21)");
                    table.ForeignKey(
                        name: "FK_flash_sale_items_product_variants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalSchema: "catalog",
                        principalTable: "product_variants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "flash_sale_counters",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    FlashSaleItemId = table.Column<long>(type: "bigint", nullable: false),
                    SaleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Sold = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flash_sale_counters", x => x.Id);
                    table.CheckConstraint("ck_flash_sale_counters_sold", "\"Sold\" >= 0");
                    table.ForeignKey(
                        name: "FK_flash_sale_counters_flash_sale_items_FlashSaleItemId",
                        column: x => x.FlashSaleItemId,
                        principalSchema: "catalog",
                        principalTable: "flash_sale_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "flash_sale_purchases",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    FlashSaleItemId = table.Column<long>(type: "bigint", nullable: false),
                    SaleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flash_sale_purchases", x => x.Id);
                    table.CheckConstraint("ck_flash_sale_purchases_quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_flash_sale_purchases_flash_sale_items_FlashSaleItemId",
                        column: x => x.FlashSaleItemId,
                        principalSchema: "catalog",
                        principalTable: "flash_sale_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "flash_sale_reminders",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    FlashSaleItemId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flash_sale_reminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_flash_sale_reminders_flash_sale_items_FlashSaleItemId",
                        column: x => x.FlashSaleItemId,
                        principalSchema: "catalog",
                        principalTable: "flash_sale_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_counters_FlashSaleItemId_SaleDate",
                schema: "catalog",
                table: "flash_sale_counters",
                columns: new[] { "FlashSaleItemId", "SaleDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_items_ProductVariantId_SlotHour",
                schema: "catalog",
                table: "flash_sale_items",
                columns: new[] { "ProductVariantId", "SlotHour" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_items_SlotHour_IsActive",
                schema: "catalog",
                table: "flash_sale_items",
                columns: new[] { "SlotHour", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_purchases_FlashSaleItemId_SaleDate_UserId",
                schema: "catalog",
                table: "flash_sale_purchases",
                columns: new[] { "FlashSaleItemId", "SaleDate", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_purchases_OrderId",
                schema: "catalog",
                table: "flash_sale_purchases",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_reminders_FlashSaleItemId",
                schema: "catalog",
                table: "flash_sale_reminders",
                column: "FlashSaleItemId");

            migrationBuilder.CreateIndex(
                name: "IX_flash_sale_reminders_UserId_FlashSaleItemId",
                schema: "catalog",
                table: "flash_sale_reminders",
                columns: new[] { "UserId", "FlashSaleItemId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "flash_sale_counters",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "flash_sale_purchases",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "flash_sale_reminders",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "flash_sale_items",
                schema: "catalog");
        }
    }
}
