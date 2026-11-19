using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Cart.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_carts_status",
                schema: "cart",
                table: "carts",
                sql: "\"Status\" IN ('ACTIVE', 'CONVERTED', 'ABANDONED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cart_items_quantity",
                schema: "cart",
                table: "cart_items",
                sql: "\"Quantity\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_cart_items_unit_price",
                schema: "cart",
                table: "cart_items",
                sql: "\"UnitPrice\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_carts_status",
                schema: "cart",
                table: "carts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cart_items_quantity",
                schema: "cart",
                table: "cart_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cart_items_unit_price",
                schema: "cart",
                table: "cart_items");
        }
    }
}
