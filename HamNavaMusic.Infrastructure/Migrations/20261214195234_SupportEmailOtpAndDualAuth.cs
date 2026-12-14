using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SupportEmailOtpAndDualAuth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OtpVerifications_PhoneNumber_IsUsed_ExpiresAt",
                table: "OtpVerifications");

            migrationBuilder.DropIndex(
                name: "IX_OtpRequestLogs_PhoneNumber_RequestedAt",
                table: "OtpRequestLogs");

            migrationBuilder.RenameColumn(
                name: "PhoneNumber",
                table: "OtpVerifications",
                newName: "Target");

            migrationBuilder.AlterColumn<string>(
                name: "Target",
                table: "OtpVerifications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(11)",
                oldMaxLength: 11);

            migrationBuilder.RenameColumn(
                name: "PhoneNumber",
                table: "OtpRequestLogs",
                newName: "Target");

            migrationBuilder.AlterColumn<string>(
                name: "Target",
                table: "OtpRequestLogs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(11)",
                oldMaxLength: 11);

            migrationBuilder.AddColumn<int>(
                name: "Channel",
                table: "OtpVerifications",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "Channel",
                table: "OtpRequestLogs",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.UpdateData(
                table: "PublicSiteSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "HeroCtaUrl",
                value: "/Account/Login");

            migrationBuilder.Sql(
                """
                UPDATE "Users"
                SET "Email" = NULLIF(LOWER(BTRIM("Email")), '')
                WHERE "Email" IS NOT NULL;

                WITH ranked AS (
                    SELECT "Id",
                           ROW_NUMBER() OVER (
                               PARTITION BY "Email"
                               ORDER BY CASE WHEN "Role" = 3 THEN 0 ELSE 1 END, "Id" ASC
                           ) AS rn
                    FROM "Users"
                    WHERE "Email" IS NOT NULL
                )
                UPDATE "Users" u
                SET "Email" = NULL
                FROM ranked r
                WHERE u."Id" = r."Id" AND r.rn > 1;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true,
                filter: "\"Email\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OtpVerifications_Target_Channel_IsUsed_ExpiresAt",
                table: "OtpVerifications",
                columns: new[] { "Target", "Channel", "IsUsed", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OtpRequestLogs_Target_Channel_RequestedAt",
                table: "OtpRequestLogs",
                columns: new[] { "Target", "Channel", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_OtpVerifications_Target_Channel_IsUsed_ExpiresAt",
                table: "OtpVerifications");

            migrationBuilder.DropIndex(
                name: "IX_OtpRequestLogs_Target_Channel_RequestedAt",
                table: "OtpRequestLogs");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "OtpVerifications");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "OtpRequestLogs");

            migrationBuilder.AlterColumn<string>(
                name: "Target",
                table: "OtpVerifications",
                type: "character varying(11)",
                maxLength: 11,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.RenameColumn(
                name: "Target",
                table: "OtpVerifications",
                newName: "PhoneNumber");

            migrationBuilder.AlterColumn<string>(
                name: "Target",
                table: "OtpRequestLogs",
                type: "character varying(11)",
                maxLength: 11,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.RenameColumn(
                name: "Target",
                table: "OtpRequestLogs",
                newName: "PhoneNumber");

            migrationBuilder.UpdateData(
                table: "PublicSiteSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "HeroCtaUrl",
                value: "#free-session");

            migrationBuilder.CreateIndex(
                name: "IX_OtpVerifications_PhoneNumber_IsUsed_ExpiresAt",
                table: "OtpVerifications",
                columns: new[] { "PhoneNumber", "IsUsed", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OtpRequestLogs_PhoneNumber_RequestedAt",
                table: "OtpRequestLogs",
                columns: new[] { "PhoneNumber", "RequestedAt" });
        }
    }
}
