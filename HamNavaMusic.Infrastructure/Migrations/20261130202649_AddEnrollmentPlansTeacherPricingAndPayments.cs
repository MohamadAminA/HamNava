using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEnrollmentPlansTeacherPricingAndPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountedPricePerSessionSnapshot",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "DurationMinutes",
                table: "StudentEnrollments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "EnrollmentPlanId",
                table: "StudentEnrollments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PaidAmount",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "PaymentType",
                table: "StudentEnrollments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodEndDate",
                table: "StudentEnrollments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PeriodMonths",
                table: "StudentEnrollments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodStartDate",
                table: "StudentEnrollments",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanNameSnapshot",
                table: "StudentEnrollments",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "StandardPricePerSessionSnapshot",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalAmount",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "EnrollmentPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InvoiceNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentTypeSnapshot = table.Column<int>(type: "integer", nullable: false),
                    PlanNameSnapshot = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DurationMinutesSnapshot = table.Column<int>(type: "integer", nullable: false),
                    PeriodMonthsSnapshot = table.Column<int>(type: "integer", nullable: false),
                    SessionCountSnapshot = table.Column<int>(type: "integer", nullable: false),
                    PricePerSessionSnapshot = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    TotalEnrollmentAmountSnapshot = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DiscountAmountSnapshot = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReferenceCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<int>(type: "integer", nullable: true),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnrollmentPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnrollmentPayments_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentPayments_Users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_EnrollmentPayments_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnrollmentPlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    StandardPricePerSession = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DiscountedPricePerSession = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    UpfrontPaymentPeriodMonths = table.Column<int>(type: "integer", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnrollmentPlans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TeacherPlanPricings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentPlanId = table.Column<int>(type: "integer", nullable: false),
                    CustomDurationMinutes = table.Column<int>(type: "integer", nullable: true),
                    CustomStandardPricePerSession = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    CustomDiscountedPricePerSession = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    CustomUpfrontPaymentPeriodMonths = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherPlanPricings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeacherPlanPricings_EnrollmentPlans_EnrollmentPlanId",
                        column: x => x.EnrollmentPlanId,
                        principalTable: "EnrollmentPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TeacherPlanPricings_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "EnrollmentPlans",
                columns: new[] { "Id", "CreatedAt", "DiscountedPricePerSession", "DisplayOrder", "DurationMinutes", "IsActive", "IsDeleted", "Name", "StandardPricePerSession", "UpdatedAt", "UpfrontPaymentPeriodMonths" },
                values: new object[,]
                {
                    { 1, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 400000m, 1, 20, true, false, "جلسه ۲۰ دقیقه‌ای", 450000m, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 3 },
                    { 2, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 600000m, 2, 40, true, false, "جلسه ۴۰ دقیقه‌ای", 675000m, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 3 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentEnrollments_EnrollmentPlanId",
                table: "StudentEnrollments",
                column: "EnrollmentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentPayments_EnrollmentId_PaidAt",
                table: "EnrollmentPayments",
                columns: new[] { "EnrollmentId", "PaidAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentPayments_InvoiceNumber",
                table: "EnrollmentPayments",
                column: "InvoiceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentPayments_RecordedByUserId",
                table: "EnrollmentPayments",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentPayments_StudentId_PaidAt",
                table: "EnrollmentPayments",
                columns: new[] { "StudentId", "PaidAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentPlans_IsActive_IsDeleted_DisplayOrder",
                table: "EnrollmentPlans",
                columns: new[] { "IsActive", "IsDeleted", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPlanPricings_EnrollmentPlanId",
                table: "TeacherPlanPricings",
                column: "EnrollmentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPlanPricings_TeacherId_EnrollmentPlanId",
                table: "TeacherPlanPricings",
                columns: new[] { "TeacherId", "EnrollmentPlanId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_StudentEnrollments_EnrollmentPlans_EnrollmentPlanId",
                table: "StudentEnrollments",
                column: "EnrollmentPlanId",
                principalTable: "EnrollmentPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(@"
                UPDATE ""StudentEnrollments""
                SET ""DurationMinutes"" = CASE WHEN ""DurationMinutes"" <= 0 THEN 20 ELSE ""DurationMinutes"" END,
                    ""PaymentType"" = CASE WHEN ""PaymentType"" = 0 THEN 1 ELSE ""PaymentType"" END,
                    ""PeriodMonths"" = CASE WHEN ""PeriodMonths"" <= 0 THEN 1 ELSE ""PeriodMonths"" END,
                    ""StandardPricePerSessionSnapshot"" = CASE WHEN ""StandardPricePerSessionSnapshot"" = 0 THEN ""SessionFee"" ELSE ""StandardPricePerSessionSnapshot"" END,
                    ""TotalAmount"" = CASE WHEN ""TotalAmount"" = 0 THEN ""SessionFee"" * ""TotalSessions"" ELSE ""TotalAmount"" END;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentEnrollments_EnrollmentPlans_EnrollmentPlanId",
                table: "StudentEnrollments");

            migrationBuilder.DropTable(
                name: "EnrollmentPayments");

            migrationBuilder.DropTable(
                name: "TeacherPlanPricings");

            migrationBuilder.DropTable(
                name: "EnrollmentPlans");

            migrationBuilder.DropIndex(
                name: "IX_StudentEnrollments_EnrollmentPlanId",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "DiscountedPricePerSessionSnapshot",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "DurationMinutes",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "EnrollmentPlanId",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PaidAmount",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PaymentType",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PeriodEndDate",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PeriodMonths",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PeriodStartDate",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PlanNameSnapshot",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "StandardPricePerSessionSnapshot",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "TotalAmount",
                table: "StudentEnrollments");
        }
    }
}
