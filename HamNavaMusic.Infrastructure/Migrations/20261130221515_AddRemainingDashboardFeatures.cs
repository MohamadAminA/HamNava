using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRemainingDashboardFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankAccountHolderName",
                table: "Users",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankCardNumber",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankIban",
                table: "Users",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "BirthDate",
                table: "Users",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CustomReferrerFixedAmount",
                table: "Users",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AppliedDiscountCodeId",
                table: "StudentEnrollments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PromoDiscountAmount",
                table: "StudentEnrollments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AppliedDiscountCode",
                table: "EnrollmentPayments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PromoDiscountAmountSnapshot",
                table: "EnrollmentPayments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "AllowReferrerWithdrawalRequests",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowTeacherDiscountCodes",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowTeacherWithdrawalRequests",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "BirthdayDiscountActiveStudentsOnly",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "BirthdayDiscountEnabled",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "BirthdayDiscountMaxAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BirthdayDiscountMinPurchaseAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "BirthdayDiscountType",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BirthdayDiscountValidDaysAfter",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BirthdayDiscountValidDaysBefore",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "BirthdayDiscountValue",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MinReferrerWithdrawalAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MinTeacherWithdrawalAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TeacherDiscountCommissionPercent",
                table: "AcademySettings",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TeacherDiscountMaxFixedAmount",
                table: "AcademySettings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TeacherDiscountMaxPercent",
                table: "AcademySettings",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "TeacherDiscountMaxUsageLimit",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "TeacherDiscountRequireApproval",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TeacherSmsDailyLimit",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "TeacherSmsEnabled",
                table: "AcademySettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TeacherSmsMaxRecipientsPerBatch",
                table: "AcademySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ContactMessages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FullName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    PhoneNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    IsReviewed = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContactMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CourseCertificates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CertificateNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VerificationCode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    InstrumentId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    CourseTitle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CompletedSessionsCount = table.Column<int>(type: "integer", nullable: false),
                    TotalHours = table.Column<decimal>(type: "numeric(6,1)", nullable: false),
                    CompletionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IssuedByUserId = table.Column<int>(type: "integer", nullable: true),
                    IsRevoked = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseCertificates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CourseCertificates_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseCertificates_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseCertificates_Users_IssuedByUserId",
                        column: x => x.IssuedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CourseCertificates_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseCertificates_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountCodes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DiscountType = table.Column<int>(type: "integer", nullable: false),
                    DiscountValue = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MaxDiscountAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    MinPurchaseAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    UsageLimit = table.Column<int>(type: "integer", nullable: true),
                    PerUserUsageLimit = table.Column<int>(type: "integer", nullable: false),
                    UsedCount = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    IsApproved = table.Column<bool>(type: "boolean", nullable: false),
                    IsBirthdayGenerated = table.Column<bool>(type: "boolean", nullable: false),
                    BirthdayCycleYear = table.Column<int>(type: "integer", nullable: true),
                    OwnerTeacherId = table.Column<int>(type: "integer", nullable: true),
                    TeacherCommissionPercent = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    TargetUserId = table.Column<int>(type: "integer", nullable: true),
                    AllowedPlanIdsCsv = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AllowedInstrumentIdsCsv = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AllowedUserIdsCsv = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountCodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscountCodes_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DiscountCodes_Users_OwnerTeacherId",
                        column: x => x.OwnerTeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountCodes_Users_TargetUserId",
                        column: x => x.TargetUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EducationalMedias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: true),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: true),
                    InstrumentId = table.Column<int>(type: "integer", nullable: true),
                    ClassSessionId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    LessonTopic = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MediaType = table.Column<int>(type: "integer", nullable: false),
                    Visibility = table.Column<int>(type: "integer", nullable: false),
                    StorageRelativePath = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    OriginalFileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    IsVisible = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EducationalMedias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EducationalMedias_ClassSessions_ClassSessionId",
                        column: x => x.ClassSessionId,
                        principalTable: "ClassSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_EducationalMedias_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_EducationalMedias_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_EducationalMedias_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EducationalMedias_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PracticeAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: true),
                    InstrumentId = table.Column<int>(type: "integer", nullable: true),
                    ClassSessionId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LessonTopic = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Instructions = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    PracticeNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    StudentProgressPercent = table.Column<int>(type: "integer", nullable: false),
                    StudentNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StudentSubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TeacherFeedback = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    TeacherReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticeAssignments_ClassSessions_ClassSessionId",
                        column: x => x.ClassSessionId,
                        principalTable: "ClassSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PracticeAssignments_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PracticeAssignments_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PracticeAssignments_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PracticeAssignments_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PublicContentItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SectionType = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Subtitle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    BadgeText = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ImagePath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    VideoPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AltText = table.Column<string>(type: "character varying(220)", maxLength: 220, nullable: true),
                    LinkUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Category = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    IsVisible = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicContentItems", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PublicSiteSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HeroTitle = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    HeroSubtitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    HeroCtaText = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    HeroCtaUrl = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    HeroBackgroundImagePath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    HeroStudentsCountText = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    HeroTeachersCountText = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    HeroInstrumentsCountText = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ShowFreeTrialBanner = table.Column<bool>(type: "boolean", nullable: false),
                    FreeTrialBadgeText = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    FreeTrialHeading = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    FreeTrialDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    FreeTrialCtaText = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ShowCtaBanner = table.Column<bool>(type: "boolean", nullable: false),
                    CtaHeading = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CtaSubtext = table.Column<string>(type: "character varying(350)", maxLength: 350, nullable: false),
                    CtaButtonText = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CtaButtonUrl = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FooterSubtitle = table.Column<string>(type: "character varying(350)", maxLength: 350, nullable: false),
                    AddressText = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    PrimaryPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SecondaryPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    MapNeshanUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    InstagramUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    TelegramUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicSiteSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReferralLinkVisits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReferrerUserId = table.Column<int>(type: "integer", nullable: false),
                    VisitorSessionKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralLinkVisits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferralLinkVisits_Users_ReferrerUserId",
                        column: x => x.ReferrerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReferrerPayouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReferrerId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    IsFullSettlement = table.Column<bool>(type: "boolean", nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PaidByUserId = table.Column<int>(type: "integer", nullable: false),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferrerPayouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferrerPayouts_Users_PaidByUserId",
                        column: x => x.PaidByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferrerPayouts_Users_ReferrerId",
                        column: x => x.ReferrerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RentalInstruments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InstrumentId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    BrandModel = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Description = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: true),
                    ImagePath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    DailyRate = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MonthlyRate = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MinRentalDays = table.Column<int>(type: "integer", nullable: false),
                    MaxRentalDays = table.Column<int>(type: "integer", nullable: false),
                    ConditionsText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalInstruments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RentalInstruments_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "SmsTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    OwnerTeacherId = table.Column<int>(type: "integer", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SmsTemplates_Users_OwnerTeacherId",
                        column: x => x.OwnerTeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DiscountRedemptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DiscountCodeId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    OriginalAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DiscountAppliedAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    FinalAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    TeacherCommissionAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    RedeemedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountRedemptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscountRedemptions_DiscountCodes_DiscountCodeId",
                        column: x => x.DiscountCodeId,
                        principalTable: "DiscountCodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscountRedemptions_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscountRedemptions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WithdrawalRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    UserRole = table.Column<int>(type: "integer", nullable: false),
                    RequestedAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BankCardNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    BankIban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    AccountHolderName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AdminNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProcessedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TeacherPayoutId = table.Column<int>(type: "integer", nullable: true),
                    ReferrerPayoutId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WithdrawalRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_ReferrerPayouts_ReferrerPayoutId",
                        column: x => x.ReferrerPayoutId,
                        principalTable: "ReferrerPayouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_TeacherPayouts_TeacherPayoutId",
                        column: x => x.TeacherPayoutId,
                        principalTable: "TeacherPayouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_Users_ProcessedByUserId",
                        column: x => x.ProcessedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RentalInventoryUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RentalInstrumentId = table.Column<int>(type: "integer", nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AssetCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ConditionStatus = table.Column<int>(type: "integer", nullable: false),
                    AvailabilityStatus = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalInventoryUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RentalInventoryUnits_RentalInstruments_RentalInstrumentId",
                        column: x => x.RentalInstrumentId,
                        principalTable: "RentalInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SmsMessageLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderUserId = table.Column<int>(type: "integer", nullable: false),
                    RecipientUserId = table.Column<int>(type: "integer", nullable: true),
                    RecipientName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    PhoneNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MessageBody = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    TemplateId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ProviderResponse = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsMessageLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SmsMessageLogs_SmsTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "SmsTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SmsMessageLogs_Users_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_SmsMessageLogs_Users_SenderUserId",
                        column: x => x.SenderUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InstrumentRentals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RentalInstrumentId = table.Column<int>(type: "integer", nullable: false),
                    RentalInventoryUnitId = table.Column<int>(type: "integer", nullable: true),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    TeacherId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RequestedStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RequestedEndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DurationDays = table.Column<int>(type: "integer", nullable: false),
                    ActualStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RentalFee = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    IsPaid = table.Column<bool>(type: "boolean", nullable: false),
                    StudentNotes = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    TeacherNotes = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    AdminNotes = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    ReturnConditionNotes = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    ReviewedByTeacherId = table.Column<int>(type: "integer", nullable: true),
                    ReviewedByAdminId = table.Column<int>(type: "integer", nullable: true),
                    RenewalRequestedDays = table.Column<int>(type: "integer", nullable: true),
                    RenewalPending = table.Column<bool>(type: "boolean", nullable: false),
                    RenewalNote = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentRentals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_RentalInstruments_RentalInstrumentId",
                        column: x => x.RentalInstrumentId,
                        principalTable: "RentalInstruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_RentalInventoryUnits_RentalInventoryUnitId",
                        column: x => x.RentalInventoryUnitId,
                        principalTable: "RentalInventoryUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_Users_ReviewedByTeacherId",
                        column: x => x.ReviewedByTeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InstrumentRentals_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.UpdateData(
                table: "AcademySettings",
                keyColumn: "Id",
                keyValue: 1,
                columns: new[] { "AllowReferrerWithdrawalRequests", "AllowTeacherDiscountCodes", "AllowTeacherWithdrawalRequests", "BirthdayDiscountActiveStudentsOnly", "BirthdayDiscountEnabled", "BirthdayDiscountMaxAmount", "BirthdayDiscountMinPurchaseAmount", "BirthdayDiscountType", "BirthdayDiscountValidDaysAfter", "BirthdayDiscountValidDaysBefore", "BirthdayDiscountValue", "MinReferrerWithdrawalAmount", "MinTeacherWithdrawalAmount", "TeacherDiscountCommissionPercent", "TeacherDiscountMaxFixedAmount", "TeacherDiscountMaxPercent", "TeacherDiscountMaxUsageLimit", "TeacherDiscountRequireApproval", "TeacherSmsDailyLimit", "TeacherSmsEnabled", "TeacherSmsMaxRecipientsPerBatch" },
                values: new object[] { true, true, true, false, true, 500000m, 0m, 1, 7, 3, 15m, 100000m, 100000m, 5m, 500000m, 20m, 50, false, 200, true, 50 });

            migrationBuilder.InsertData(
                table: "PublicContentItems",
                columns: new[] { "Id", "AltText", "BadgeText", "Category", "CreatedAt", "Description", "DisplayOrder", "ImagePath", "IsVisible", "LinkUrl", "SectionType", "Subtitle", "Title", "UpdatedAt", "VideoPath" },
                values: new object[,]
                {
                    { 1, "جلسه آموزش پیانو با اساتید آکادمی موسیقی هم نوا", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 1, "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", true, null, 1, null, "تدریس مدرسین", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 2, "نوازندگی هنرجویان در آکادمی موسیقی هم نوا", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 2, "/assets/media/img/students/makan-xylophone.png", true, null, 1, null, "نوازندگی هنرجویان", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 3, "کلاس‌ها و فضای تمرین آکادمی موسیقی هم نوا", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 3, "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", true, null, 1, null, "فضای مجموعه", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 4, "تدریس ویولن و اجراهای هنرجویی در آکادمی موسیقی هم نوا", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 4, "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", true, null, 1, null, "رویداد ها و اجراها", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 5, "اهورا آرمان‌فر", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 1, "/assets/media/img/teachers/ahoora%20armanfar.jpg", true, null, 2, "مدرس گیتار بیس", "اهورا آرمان‌فر", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 6, "امیرعلی ابراهیمی", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 2, "/assets/media/img/teachers/amir%20ali%20ebrahimi.jpg", true, null, 2, "مدرس گیتار و گیتار الکتریک", "امیرعلی ابراهیمی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 7, "محمدامین آقاکبیری", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 3, "/assets/media/img/teachers/mohammad%20amin%20aghakabiri.png", true, null, 2, "مدرس بلز، ملودیکا، پیانو، ارگ و کالیمبا", "محمدامین آقاکبیری", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 8, "معین میرزایی", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 4, "/assets/media/img/teachers/moein%20mirzaie.png", true, null, 2, "مدرس گیتار", "معین میرزایی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 9, "مهدی فرزانه", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 5, "/assets/media/img/teachers/mehdi%20farzane.png", true, null, 2, "مدرس ویولن", "مهدی فرزانه", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 10, "اجرای بلز توسط ماکان نصیری خوزانی", "هنرجوی بلز", null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 1, "/assets/media/img/students/makan-xylophone.png", true, null, 3, "۷ ساله، ۱ سال سابقه نوازندگی", "ماکان نصیری خوزانی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 11, "کلاس گروهی گیتار در آکادمی موسیقی هم نوا", "کلاس گروهی", null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 2, "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", true, null, 3, "اجرای گروهی گیتار و هم‌نوازی هنرجویان", "کلاس گروهی هم‌نوازی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 12, "اجرای پیانو در آکادمی موسیقی هم نوا", "هنرجوی پیانو", null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 3, "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", true, null, 3, "۱۳ ساله، ۲ سال سابقه نوازندگی", "سارا کاظمی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/assets/media/video/teaching-videos/piano.mp4" },
                    { 13, "اجرای ویولن در آکادمی موسیقی هم نوا", "هنرجوی ویولن", null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 4, "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", true, null, 3, "۱۶ ساله، ۲ سال سابقه نوازندگی", "آیدا محمدی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/assets/media/video/teaching-videos/violin.mp4" },
                    { 14, "تاثیر موسیقی بر خلاقیت کودکان", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "بررسی تاثیر یادگیری موسیقی بر رشد خلاقیت، تخیل و توانایی‌های ذهنی کودکان.", 1, "/assets/media/img/blog/violin%20girlpng.png", true, null, 4, null, "تاثیر موسیقی بر خلاقیت کودکان", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 15, "بهترین سن برای شروع موسیقی", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "راهنمای انتخاب سن مناسب برای شروع یادگیری ساز و آشنایی با دنیای موسیقی.", 2, "/assets/media/img/blog/theory%20boy.png", true, null, 4, null, "بهترین سن برای شروع موسیقی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 16, "نت‌خوانی را ساده‌تر یاد بگیریم", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "آشنایی مقدماتی با نت‌ها، ریتم و اصول خواندن نت‌های موسیقی.", 3, "/assets/media/img/blog/note.png", true, null, 4, null, "نت‌خوانی را ساده‌تر یاد بگیریم", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 17, "استعداد یا تمرین و تکرار؟", null, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "بررسی نقش استمرار، برنامه‌ریزی و تمرین اصولی در پیشرفت موسیقی.", 4, "/assets/media/img/blog/piano%20girl.png", true, null, 4, null, "استعداد یا تمرین و تکرار؟", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 18, "کلاس تخصصی پیانو", null, "فضای آموزشی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "نمای کلاس آموزشی پیانو آکادمی هم نوا", 1, "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", true, null, 5, null, "کلاس تخصصی پیانو", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null },
                    { 19, "اجرای ویولن هنرجویی", null, "اجرا و تمرین", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "تمرین و اجرای قطعات کلاسیک ویولن", 2, "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", true, null, 5, null, "اجرای ویولن هنرجویی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "/assets/media/video/teaching-videos/violin.mp4" },
                    { 20, "تمرین گروهی گیتار", null, "هم‌نوازی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "جلسات هم‌نوازی و هارمونی گروهی", 3, "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", true, null, 5, null, "تمرین گروهی گیتار", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null }
                });

            migrationBuilder.InsertData(
                table: "PublicSiteSettings",
                columns: new[] { "Id", "AddressText", "CtaButtonText", "CtaButtonUrl", "CtaHeading", "CtaSubtext", "FooterSubtitle", "FreeTrialBadgeText", "FreeTrialCtaText", "FreeTrialDescription", "FreeTrialHeading", "HeroBackgroundImagePath", "HeroCtaText", "HeroCtaUrl", "HeroInstrumentsCountText", "HeroStudentsCountText", "HeroSubtitle", "HeroTeachersCountText", "HeroTitle", "InstagramUrl", "MapNeshanUrl", "PrimaryPhone", "SecondaryPhone", "ShowCtaBanner", "ShowFreeTrialBanner", "TelegramUrl", "UpdatedAt" },
                values: new object[] { 1, "خیابان چهارباغ پایین، بعد از بانک ملی، نرسیده به دروازه دولت، طبقه بالا پاساژ عبداللهی، واحد ۴", "ثبت‌نام در کلاس‌ها", "/Account/Login", "آیا آماده شروع هستی؟", "همین حالا می‌توانید برای جلسه مشاوره و تعیین سطح رایگان خود اقدام کنید.", "آموزش حرفه‌ای موسیقی برای علاقه‌مندان", "هدیه شروع یادگیری در آکادمی هم نوا", "شروع جلسات رایگان", "«بدون پرداخت هزینه، موسیقی رو شروع کنین، با فضای آموزش و اساتید آشنا شین و مسیر یادگیری رو بدون هزینه شروع کنین.»", "۶ جلسه اول رایگان؛ یک ماه و نیم شروع رایگان با هم نوا!", "/assets/media/img/hero-background.png", "شروع جلسه رایگان", "#free-session", "+۱۰", "+۱۲۵", "خوش اومدی، اینجا هم نواست.\nجایی برای یادگیری موسیقی، آشنایی با سازها و پیدا کردن مسیر خودت.", "+۱۵", "آکادمی موسیقی هم نوا", "https://www.instagram.com/mr.amin_piano", "https://nshn.ir/2bZ3fpyxnbVZ", "0913 456 9176", "0901 334 8988", true, true, null, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.InsertData(
                table: "SmsTemplates",
                columns: new[] { "Id", "Body", "Category", "CreatedAt", "IsActive", "OwnerTeacherId", "Title" },
                values: new object[,]
                {
                    { 1, "سلام {StudentName} عزیز، یادآوری می‌شود جلسه کلاس موسیقی شما طبق برنامه برقرار است. آکادمی هم‌نوا", "برنامه کلاسی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, null, "یادآوری جلسه کلاس" },
                    { 2, "سلام {StudentName} عزیز، لطفاً تمرین‌های ثبت‌شده در دفتر تمرین خود را پیش از جلسه بعدی با دقت مرور و گزارش تمرین را ثبت کنید.", "دفتر تمرین", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, null, "پیگیری تمرین هفتگی" },
                    { 3, "سلام {StudentName} عزیز، ویدیو/جزوه آموزشی جدیدی برای شما در پنل هنرجوی هم‌نوا بارگذاری شد.", "محتوای آموزشی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, null, "ارسال ویدیوی آموزشی جدید" },
                    { 4, "سلام {StudentName} عزیز، از تلاش و پیشرفت شما در تمرین‌های اخیر بسیار خرسندیم. با همین انرژی ادامه دهید!", "انگیزشی", new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, null, "تبریک و تشویق پیشرفت" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentEnrollments_AppliedDiscountCodeId",
                table: "StudentEnrollments",
                column: "AppliedDiscountCodeId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_CertificateNumber",
                table: "CourseCertificates",
                column: "CertificateNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_EnrollmentId",
                table: "CourseCertificates",
                column: "EnrollmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_InstrumentId",
                table: "CourseCertificates",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_IssuedByUserId",
                table: "CourseCertificates",
                column: "IssuedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_StudentId",
                table: "CourseCertificates",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_TeacherId",
                table: "CourseCertificates",
                column: "TeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseCertificates_VerificationCode",
                table: "CourseCertificates",
                column: "VerificationCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountCodes_Code",
                table: "DiscountCodes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountCodes_CreatedByUserId",
                table: "DiscountCodes",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountCodes_IsActive_IsApproved",
                table: "DiscountCodes",
                columns: new[] { "IsActive", "IsApproved" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountCodes_OwnerTeacherId",
                table: "DiscountCodes",
                column: "OwnerTeacherId");

            migrationBuilder.CreateIndex(
                name: "UX_DiscountCodes_Birthday_User_Cycle",
                table: "DiscountCodes",
                columns: new[] { "TargetUserId", "BirthdayCycleYear" },
                unique: true,
                filter: "\"IsBirthdayGenerated\" = true AND \"TargetUserId\" IS NOT NULL AND \"BirthdayCycleYear\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_DiscountCodeId_UserId",
                table: "DiscountRedemptions",
                columns: new[] { "DiscountCodeId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_EnrollmentId",
                table: "DiscountRedemptions",
                column: "EnrollmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_UserId",
                table: "DiscountRedemptions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_EducationalMedias_ClassSessionId",
                table: "EducationalMedias",
                column: "ClassSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_EducationalMedias_EnrollmentId",
                table: "EducationalMedias",
                column: "EnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EducationalMedias_InstrumentId",
                table: "EducationalMedias",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_EducationalMedias_StudentId_IsVisible",
                table: "EducationalMedias",
                columns: new[] { "StudentId", "IsVisible" });

            migrationBuilder.CreateIndex(
                name: "IX_EducationalMedias_TeacherId_IsVisible_CreatedAt",
                table: "EducationalMedias",
                columns: new[] { "TeacherId", "IsVisible", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentRentals_RentalInstrumentId",
                table: "InstrumentRentals",
                column: "RentalInstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentRentals_ReviewedByAdminId",
                table: "InstrumentRentals",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentRentals_ReviewedByTeacherId",
                table: "InstrumentRentals",
                column: "ReviewedByTeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentRentals_StudentId_Status",
                table: "InstrumentRentals",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentRentals_TeacherId_Status",
                table: "InstrumentRentals",
                columns: new[] { "TeacherId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_InstrumentRentals_Unit_Active",
                table: "InstrumentRentals",
                column: "RentalInventoryUnitId",
                unique: true,
                filter: "\"RentalInventoryUnitId\" IS NOT NULL AND \"Status\" IN (3, 4)");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAssignments_ClassSessionId",
                table: "PracticeAssignments",
                column: "ClassSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAssignments_EnrollmentId",
                table: "PracticeAssignments",
                column: "EnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAssignments_InstrumentId",
                table: "PracticeAssignments",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAssignments_StudentId_Status_DueDate",
                table: "PracticeAssignments",
                columns: new[] { "StudentId", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAssignments_TeacherId_StudentId_Status",
                table: "PracticeAssignments",
                columns: new[] { "TeacherId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PublicContentItems_SectionType_IsVisible_DisplayOrder",
                table: "PublicContentItems",
                columns: new[] { "SectionType", "IsVisible", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ReferralLinkVisits_ReferrerUserId_VisitorSessionKey",
                table: "ReferralLinkVisits",
                columns: new[] { "ReferrerUserId", "VisitorSessionKey" });

            migrationBuilder.CreateIndex(
                name: "IX_ReferrerPayouts_PaidByUserId",
                table: "ReferrerPayouts",
                column: "PaidByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferrerPayouts_ReferrerId_PaidAt",
                table: "ReferrerPayouts",
                columns: new[] { "ReferrerId", "PaidAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RentalInstruments_InstrumentId",
                table: "RentalInstruments",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_RentalInstruments_IsActive",
                table: "RentalInstruments",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_RentalInventoryUnits_RentalInstrumentId_AvailabilityStatus",
                table: "RentalInventoryUnits",
                columns: new[] { "RentalInstrumentId", "AvailabilityStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_RentalInventoryUnits_SerialNumber",
                table: "RentalInventoryUnits",
                column: "SerialNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessageLogs_BatchId",
                table: "SmsMessageLogs",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessageLogs_RecipientUserId",
                table: "SmsMessageLogs",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessageLogs_SenderUserId_CreatedAt",
                table: "SmsMessageLogs",
                columns: new[] { "SenderUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsMessageLogs_TemplateId",
                table: "SmsMessageLogs",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_SmsTemplates_OwnerTeacherId_IsActive",
                table: "SmsTemplates",
                columns: new[] { "OwnerTeacherId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_ProcessedByUserId",
                table: "WithdrawalRequests",
                column: "ProcessedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_ReferrerPayoutId",
                table: "WithdrawalRequests",
                column: "ReferrerPayoutId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_TeacherPayoutId",
                table: "WithdrawalRequests",
                column: "TeacherPayoutId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_UserId_Status_CreatedAt",
                table: "WithdrawalRequests",
                columns: new[] { "UserId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_UserRole_Status",
                table: "WithdrawalRequests",
                columns: new[] { "UserRole", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_StudentEnrollments_DiscountCodes_AppliedDiscountCodeId",
                table: "StudentEnrollments",
                column: "AppliedDiscountCodeId",
                principalTable: "DiscountCodes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentEnrollments_DiscountCodes_AppliedDiscountCodeId",
                table: "StudentEnrollments");

            migrationBuilder.DropTable(
                name: "ContactMessages");

            migrationBuilder.DropTable(
                name: "CourseCertificates");

            migrationBuilder.DropTable(
                name: "DiscountRedemptions");

            migrationBuilder.DropTable(
                name: "EducationalMedias");

            migrationBuilder.DropTable(
                name: "InstrumentRentals");

            migrationBuilder.DropTable(
                name: "PracticeAssignments");

            migrationBuilder.DropTable(
                name: "PublicContentItems");

            migrationBuilder.DropTable(
                name: "PublicSiteSettings");

            migrationBuilder.DropTable(
                name: "ReferralLinkVisits");

            migrationBuilder.DropTable(
                name: "SmsMessageLogs");

            migrationBuilder.DropTable(
                name: "WithdrawalRequests");

            migrationBuilder.DropTable(
                name: "DiscountCodes");

            migrationBuilder.DropTable(
                name: "RentalInventoryUnits");

            migrationBuilder.DropTable(
                name: "SmsTemplates");

            migrationBuilder.DropTable(
                name: "ReferrerPayouts");

            migrationBuilder.DropTable(
                name: "RentalInstruments");

            migrationBuilder.DropIndex(
                name: "IX_StudentEnrollments_AppliedDiscountCodeId",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "BankAccountHolderName",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BankCardNumber",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BankIban",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BirthDate",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CustomReferrerFixedAmount",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "AppliedDiscountCodeId",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "PromoDiscountAmount",
                table: "StudentEnrollments");

            migrationBuilder.DropColumn(
                name: "AppliedDiscountCode",
                table: "EnrollmentPayments");

            migrationBuilder.DropColumn(
                name: "PromoDiscountAmountSnapshot",
                table: "EnrollmentPayments");

            migrationBuilder.DropColumn(
                name: "AllowReferrerWithdrawalRequests",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "AllowTeacherDiscountCodes",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "AllowTeacherWithdrawalRequests",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountActiveStudentsOnly",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountEnabled",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountMaxAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountMinPurchaseAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountType",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountValidDaysAfter",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountValidDaysBefore",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "BirthdayDiscountValue",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "MinReferrerWithdrawalAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "MinTeacherWithdrawalAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherDiscountCommissionPercent",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherDiscountMaxFixedAmount",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherDiscountMaxPercent",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherDiscountMaxUsageLimit",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherDiscountRequireApproval",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherSmsDailyLimit",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherSmsEnabled",
                table: "AcademySettings");

            migrationBuilder.DropColumn(
                name: "TeacherSmsMaxRecipientsPerBatch",
                table: "AcademySettings");
        }
    }
}
