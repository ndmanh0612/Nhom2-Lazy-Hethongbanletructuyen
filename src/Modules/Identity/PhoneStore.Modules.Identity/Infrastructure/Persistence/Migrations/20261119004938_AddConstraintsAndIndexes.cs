using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PhoneStore.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConstraintsAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Dọn dữ liệu cũ để ràng buộc mới áp dụng được:
            // 1) chuẩn hoá số điện thoại về dạng 0xxxxxxxxx, 2) email viết thường,
            // 3) số điện thoại trùng: giữ tài khoản tạo sớm nhất, các tài khoản còn lại bỏ trống số.
            migrationBuilder.Sql("""
                UPDATE identity.users SET "Email" = lower("Email") WHERE "Email" <> lower("Email");
                UPDATE identity.users SET "Phone" = regexp_replace("Phone", '[^0-9+]', '', 'g') WHERE "Phone" IS NOT NULL;
                UPDATE identity.users SET "Phone" = '0' || substr("Phone", 4) WHERE "Phone" LIKE '+84%';
                UPDATE identity.users SET "Phone" = '0' || substr("Phone", 3) WHERE "Phone" LIKE '84%' AND length("Phone") = 11;
                UPDATE identity.users SET "Phone" = NULL WHERE "Phone" = '';
                UPDATE identity.users u SET "Phone" = NULL
                WHERE "Phone" IS NOT NULL
                  AND EXISTS (SELECT 1 FROM identity.users o WHERE o."Phone" = u."Phone" AND o."Id" < u."Id");
                """);

            migrationBuilder.CreateIndex(
                name: "IX_users_Phone",
                schema: "identity",
                table: "users",
                column: "Phone",
                unique: true,
                filter: "\"Phone\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_email_lower",
                schema: "identity",
                table: "users",
                sql: "\"Email\" = lower(\"Email\")");

            migrationBuilder.AddCheckConstraint(
                name: "ck_users_role",
                schema: "identity",
                table: "users",
                sql: "\"Role\" IN ('CUSTOMER', 'STAFF', 'ADMIN')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_users_Phone",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_email_lower",
                schema: "identity",
                table: "users");

            migrationBuilder.DropCheckConstraint(
                name: "ck_users_role",
                schema: "identity",
                table: "users");
        }
    }
}
