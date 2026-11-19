using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_orders_CustomerId",
                schema: "ordering",
                table: "orders");

            migrationBuilder.CreateIndex(
                name: "IX_orders_CustomerId_CreatedAt",
                schema: "ordering",
                table: "orders",
                columns: new[] { "CustomerId", "CreatedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_amounts",
                schema: "ordering",
                table: "orders",
                sql: "\"Subtotal\" >= 0 AND \"ShippingFee\" >= 0 AND \"TotalAmount\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_status",
                schema: "ordering",
                table: "orders",
                sql: "\"Status\" IN ('PENDING', 'CONFIRMED', 'SHIPPING', 'DELIVERED', 'DELIVERY_FAILED', 'CANCELLED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_order_items_quantity",
                schema: "ordering",
                table: "order_items",
                sql: "\"Quantity\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_order_items_unit_price",
                schema: "ordering",
                table: "order_items",
                sql: "\"UnitPrice\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_orders_CustomerId_CreatedAt",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_amounts",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_status",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_order_items_quantity",
                schema: "ordering",
                table: "order_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_order_items_unit_price",
                schema: "ordering",
                table: "order_items");

            migrationBuilder.CreateIndex(
                name: "IX_orders_CustomerId",
                schema: "ordering",
                table: "orders",
                column: "CustomerId");
        }
    }
}
