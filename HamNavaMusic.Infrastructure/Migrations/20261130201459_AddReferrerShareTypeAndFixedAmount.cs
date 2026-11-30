using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReferrerShareTypeAndFixedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ReferrerShareFixedAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "ReferrerShareType",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "AcademySettings",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "ReferrerShareFixedAmount", "ReferrerShareType" },
                values: new object[] { 200000m, 2 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReferrerShareFixedAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "ReferrerShareType",
                table: "AcademySettings");
        }
    }
}
