using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTermOrdersAndStudentWallet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "WalletBalance",
                table: "Users",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "EnrollmentId",
                table: "EnrollmentPayments",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.CreateTable(
                name: "TermPaymentOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OrderNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    InstrumentId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentPlanId = table.Column<int>(type: "integer", nullable: false),
                    PlanNameSnapshot = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    PaymentType = table.Column<int>(type: "integer", nullable: false),
                    PeriodMonths = table.Column<int>(type: "integer", nullable: false),
                    PeriodStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ScheduledDaysJson = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CalculatedSessions = table.Column<int>(type: "integer", nullable: false),
                    ApprovedSessions = table.Column<int>(type: "integer", nullable: true),
                    PricePerSession = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    StandardTotalAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PlanDiscountAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    AppliedDiscountCodeId = table.Column<int>(type: "integer", nullable: true),
                    AppliedDiscountCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    PromoDiscountAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    WalletUsedAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PayableAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PaymentMethod = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ZarinpalAuthority = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ZarinpalRefId = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ReceiptImagePath = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ReceiptUploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewerUserId = table.Column<int>(type: "integer", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewerNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedEnrollmentId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TermPaymentOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_DiscountCodes_AppliedDiscountCodeId",
                        column: x => x.AppliedDiscountCodeId,
                        principalTable: "DiscountCodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_EnrollmentPlans_EnrollmentPlanId",
                        column: x => x.EnrollmentPlanId,
                        principalTable: "EnrollmentPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_StudentEnrollments_CreatedEnrollmentId",
                        column: x => x.CreatedEnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_Users_ReviewerUserId",
                        column: x => x.ReviewerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TermPaymentOrders_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StudentWalletTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    TransactionType = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    TermPaymentOrderId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentWalletTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentWalletTransactions_TermPaymentOrders_TermPaymentOrde~",
                        column: x => x.TermPaymentOrderId,
                        principalTable: "TermPaymentOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StudentWalletTransactions_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StudentWalletTransactions_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentWalletTransactions_CreatedByUserId",
                table: "StudentWalletTransactions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentWalletTransactions_StudentId_CreatedAt",
                table: "StudentWalletTransactions",
                columns: new[] { "StudentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentWalletTransactions_TermPaymentOrderId",
                table: "StudentWalletTransactions",
                column: "TermPaymentOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_AppliedDiscountCodeId",
                table: "TermPaymentOrders",
                column: "AppliedDiscountCodeId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_CreatedEnrollmentId",
                table: "TermPaymentOrders",
                column: "CreatedEnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_EnrollmentPlanId",
                table: "TermPaymentOrders",
                column: "EnrollmentPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_InstrumentId",
                table: "TermPaymentOrders",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_OrderNumber",
                table: "TermPaymentOrders",
                column: "OrderNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_ReviewerUserId",
                table: "TermPaymentOrders",
                column: "ReviewerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_StudentId_Status_CreatedAt",
                table: "TermPaymentOrders",
                columns: new[] { "StudentId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_TeacherId_Status_CreatedAt",
                table: "TermPaymentOrders",
                columns: new[] { "TeacherId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TermPaymentOrders_ZarinpalAuthority",
                table: "TermPaymentOrders",
                column: "ZarinpalAuthority");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentWalletTransactions");

            migrationBuilder.DropTable(
                name: "TermPaymentOrders");

            migrationBuilder.DropColumn(
                name: "WalletBalance",
                table: "Users");

            migrationBuilder.AlterColumn<int>(
                name: "EnrollmentId",
                table: "EnrollmentPayments",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
