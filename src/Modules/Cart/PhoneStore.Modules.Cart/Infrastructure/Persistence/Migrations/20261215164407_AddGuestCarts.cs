using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Cart.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGuestCarts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                schema: "cart",
                table: "carts",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<string>(
                name: "GuestKey",
                schema: "cart",
                table: "carts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_carts_GuestKey",
                schema: "cart",
                table: "carts",
                column: "GuestKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_carts_GuestKey",
                schema: "cart",
                table: "carts");

            migrationBuilder.DropColumn(
                name: "GuestKey",
                schema: "cart",
                table: "carts");

            migrationBuilder.AlterColumn<long>(
                name: "UserId",
                schema: "cart",
                table: "carts",
                type: "bigint",
                nullable: false,
                // Fail the rollback if guest rows still exist. The old schema cannot represent them.
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }
    }
}
