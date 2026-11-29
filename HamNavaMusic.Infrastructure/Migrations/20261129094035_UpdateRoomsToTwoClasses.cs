using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateRoomsToTwoClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Code", "Name", "Notes" },
                values: new object[] { "CLS-1", "کلاس ۱ (بزرگ)", "کلاس بزرگ آموزشگاه" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 2,
                columns: new[] { "Code", "Name", "Notes" },
                values: new object[] { "CLS-3", "کلاس ۳ (کوچیک)", "کلاس کوچک آموزشگاه" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 3,
                columns: new[] { "IsActive", "Notes" },
                values: new object[] { false, "غیرفعال" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 4,
                columns: new[] { "IsActive", "Notes" },
                values: new object[] { false, "غیرفعال" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Code", "Name", "Notes" },
                values: new object[] { "RM-101", "اتاق پیانو ۱ (گرند)", "مجهز به پیانو آکوستیک و کیبورد" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 2,
                columns: new[] { "Code", "Name", "Notes" },
                values: new object[] { "RM-102", "اتاق ویولن و زهی ۲", "آکوستیک تخصصی سازهای زهی" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 3,
                columns: new[] { "IsActive", "Notes" },
                values: new object[] { true, "مجهز به آمپلی‌فایر و سازهای گیتار" });

            migrationBuilder.UpdateData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 4,
                columns: new[] { "IsActive", "Notes" },
                values: new object[] { true, "مناسب سنتور، تار و سه‌تار" });
        }
    }
}
