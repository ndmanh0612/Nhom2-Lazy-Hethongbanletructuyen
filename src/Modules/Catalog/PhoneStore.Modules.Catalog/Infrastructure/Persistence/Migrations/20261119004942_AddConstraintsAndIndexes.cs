using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_reviews_UserId",
                schema: "catalog",
                table: "reviews",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_products_IsActive_CreatedAt",
                schema: "catalog",
                table: "products",
                columns: new[] { "IsActive", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_product_variants_Price",
                schema: "catalog",
                table: "product_variants",
                column: "Price");

            migrationBuilder.AddCheckConstraint(
                name: "ck_product_variants_original_price",
                schema: "catalog",
                table: "product_variants",
                sql: "\"OriginalPrice\" IS NULL OR \"OriginalPrice\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_product_variants_price",
                schema: "catalog",
                table: "product_variants",
                sql: "\"Price\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_product_variants_stock",
                schema: "catalog",
                table: "product_variants",
                sql: "\"StockQuantity\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_reviews_UserId",
                schema: "catalog",
                table: "reviews");

            migrationBuilder.DropIndex(
                name: "IX_products_IsActive_CreatedAt",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropIndex(
                name: "IX_product_variants_Price",
                schema: "catalog",
                table: "product_variants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_product_variants_original_price",
                schema: "catalog",
                table: "product_variants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_product_variants_price",
                schema: "catalog",
                table: "product_variants");

            migrationBuilder.DropCheckConstraint(
                name: "ck_product_variants_stock",
                schema: "catalog",
                table: "product_variants");
        }
    }
}
