using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Order.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQrBankPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankAccountName",
                schema: "ordering",
                table: "orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountNumber",
                schema: "ordering",
                table: "orders",
                type: "character varying(19)",
                maxLength: 19,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBin",
                schema: "ordering",
                table: "orders",
                type: "character varying(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankName",
                schema: "ordering",
                table: "orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                schema: "ordering",
                table: "orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "UNPAID");

            migrationBuilder.AddColumn<string>(
                name: "TransferReference",
                schema: "ordering",
                table: "orders",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true);

            // xmin already exists as a PostgreSQL system column; enabling concurrency needs no DDL.
            migrationBuilder.Sql("UPDATE ordering.orders SET \"PaymentStatus\" = 'PAID' WHERE \"PaymentMethod\" = 'COD' AND \"Status\" = 'DELIVERED';");

            migrationBuilder.CreateTable(
                name: "bank_transfer_receipts",
                schema: "ordering",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankTransactionId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmedBy = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bank_transfer_receipts", x => x.Id);
                    table.CheckConstraint("ck_bank_receipts_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_bank_receipts_kind", "\"Kind\" IN ('PAYMENT', 'REFUND')");
                    table.ForeignKey(
                        name: "FK_bank_transfer_receipts_orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "ordering",
                        principalTable: "orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_orders_TransferReference",
                schema: "ordering",
                table: "orders",
                column: "TransferReference",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_payment_method",
                schema: "ordering",
                table: "orders",
                sql: "\"PaymentMethod\" IN ('COD', 'QR')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_payment_status",
                schema: "ordering",
                table: "orders",
                sql: "\"PaymentStatus\" IN ('UNPAID', 'PAID', 'REFUND_PENDING', 'REFUNDED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_qr_account",
                schema: "ordering",
                table: "orders",
                sql: "\"PaymentMethod\" <> 'QR' OR (\"TransferReference\" IS NOT NULL AND \"BankBin\" IS NOT NULL AND \"BankAccountNumber\" IS NOT NULL AND \"BankAccountName\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_bank_transfer_receipts_BankTransactionId",
                schema: "ordering",
                table: "bank_transfer_receipts",
                column: "BankTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bank_transfer_receipts_OrderId_Kind",
                schema: "ordering",
                table: "bank_transfer_receipts",
                columns: new[] { "OrderId", "Kind" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bank_transfer_receipts",
                schema: "ordering");

            migrationBuilder.DropIndex(
                name: "IX_orders_TransferReference",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_payment_method",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_payment_status",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_qr_account",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "BankAccountName",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "BankAccountNumber",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "BankBin",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "BankName",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                schema: "ordering",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "TransferReference",
                schema: "ordering",
                table: "orders");


        }
    }
}
