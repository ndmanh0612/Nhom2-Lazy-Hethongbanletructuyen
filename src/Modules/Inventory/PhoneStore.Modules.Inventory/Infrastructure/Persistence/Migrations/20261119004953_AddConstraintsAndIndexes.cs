using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_product_stocks_quantity",
                schema: "inventory",
                table: "product_stocks",
                sql: "\"StockQuantity\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_product_stocks_quantity",
                schema: "inventory",
                table: "product_stocks");
        }
    }
}
