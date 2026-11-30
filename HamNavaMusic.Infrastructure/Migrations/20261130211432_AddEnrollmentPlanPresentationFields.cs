using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEnrollmentPlanPresentationFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "EnrollmentPlans",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FeaturesText",
                table: "EnrollmentPlans",
                type: "character varying(1500)",
                maxLength: 1500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPopular",
                table: "EnrollmentPlans",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PopularBadgeText",
                table: "EnrollmentPlans",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "EnrollmentPlans",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "Description", "FeaturesText", "IsPopular", "PopularBadgeText" },
                values: new object[] { "شروع اصولی و منظم برای یادگیری مستمر در طول هفته", "مدت زمان هر جلسه: ۲۰ دقیقه\nقابل انتخاب برای ۱ تا ۳ ماه\nامکان انتخاب استاد دلخواه", true, "محبوب‌ترین انتخاب" });

            migrationBuilder.UpdateData(
                table: "EnrollmentPlans",
                keyColumn: "Id",
                keyValue: 2,
                columns: new[] { "Description", "FeaturesText", "IsPopular", "PopularBadgeText" },
                values: new object[] { "زمان بیشتر برای تمرین تکنیک، رپرتوار و پیشرفت عمیق‌تر", "مدت زمان هر جلسه: ۴۰ دقیقه\nقابل انتخاب برای ۱ تا ۳ ماه\nامکان انتخاب استاد دلخواه", false, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Description",
                table: "EnrollmentPlans");

            migrationBuilder.DropColumn(
                name: "FeaturesText",
                table: "EnrollmentPlans");

            migrationBuilder.DropColumn(
                name: "IsPopular",
                table: "EnrollmentPlans");

            migrationBuilder.DropColumn(
                name: "PopularBadgeText",
                table: "EnrollmentPlans");
        }
    }
}
