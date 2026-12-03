using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PhoneStore.Modules.Catalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogEngagementAndSearchIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                schema: "catalog",
                table: "products",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "reviews",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    ReviewerName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reviews", x => x.Id);
                    table.CheckConstraint("ck_reviews_rating", "\"Rating\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_reviews_products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wishlist_items",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wishlist_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_wishlist_items_products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_products_SearchText_Trgm",
                schema: "catalog",
                table: "products",
                column: "SearchText")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_reviews_ProductId_UserId",
                schema: "catalog",
                table: "reviews",
                columns: new[] { "ProductId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_wishlist_items_ProductId",
                schema: "catalog",
                table: "wishlist_items",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_wishlist_items_UserId_ProductId",
                schema: "catalog",
                table: "wishlist_items",
                columns: new[] { "UserId", "ProductId" },
                unique: true);

            // P2-B: Backfill SearchText cho dữ liệu sản phẩm cũ (chữ thường, bỏ dấu tiếng Việt).
            migrationBuilder.Sql("""
                UPDATE catalog.products p
                SET "SearchText" = trim(regexp_replace(
                    translate(
                        lower(coalesce(p."Name", '') || ' ' || coalesce(b."Name", '') || ' ' || coalesce(c."Name", '')),
                        'áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ',
                        'aaaaaaaaaaaaaaaaadeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyy'
                    ),
                    '\s+', ' ', 'g'
                ))
                FROM catalog.brands b, catalog.categories c
                WHERE p."BrandId" = b."Id" AND p."CategoryId" = c."Id";
                """);

            // P2-B: Kiểm tra trùng tên không phân biệt hoa/thường trước khi tạo unique index.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM catalog.categories
                        GROUP BY lower("Name")
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Phát hiện danh mục trùng tên (không phân biệt hoa/thường) trong catalog.categories. Vui lòng xử lý dữ liệu trùng trước khi áp dụng unique index.';
                    END IF;

                    IF EXISTS (
                        SELECT 1 FROM catalog.brands
                        GROUP BY lower("Name")
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Phát hiện thương hiệu trùng tên (không phân biệt hoa/thường) trong catalog.brands. Vui lòng xử lý dữ liệu trùng trước khi áp dụng unique index.';
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_categories_Name_Lower"
                    ON catalog.categories (lower("Name"));
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_brands_Name_Lower"
                    ON catalog.brands (lower("Name"));
                CREATE INDEX IF NOT EXISTS "IX_product_variants_Sku_Trgm"
                    ON catalog.product_variants USING gin ("Sku" gin_trgm_ops);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS catalog."IX_product_variants_Sku_Trgm";
                DROP INDEX IF EXISTS catalog."IX_brands_Name_Lower";
                DROP INDEX IF EXISTS catalog."IX_categories_Name_Lower";
                """);

            migrationBuilder.DropTable(
                name: "reviews",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "wishlist_items",
                schema: "catalog");

            migrationBuilder.DropIndex(
                name: "IX_products_SearchText_Trgm",
                schema: "catalog",
                table: "products");

            migrationBuilder.DropColumn(
                name: "SearchText",
                schema: "catalog",
                table: "products");
        }
    }
}
