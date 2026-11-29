using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialAuthAndOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Instruments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EnglishName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ImagePath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Instruments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OtpRequestLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PhoneNumber = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtpRequestLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OtpVerifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PhoneNumber = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    IsUsed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OtpVerifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PhoneNumber = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Gender = table.Column<int>(type: "integer", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ReferralCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReferredByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Users_Users_ReferredByUserId",
                        column: x => x.ReferredByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AvailableClassTimes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    InstrumentId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    DayOfWeekLabel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    StartTime = table.Column<TimeSpan>(type: "interval", nullable: false),
                    EndTime = table.Column<TimeSpan>(type: "interval", nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    ReservedCount = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvailableClassTimes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvailableClassTimes_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "StudentInstruments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    InstrumentId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentInstruments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentInstruments_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentInstruments_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudentClassTimeSelections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    AvailableClassTimeId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentClassTimeSelections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentClassTimeSelections_AvailableClassTimes_AvailableCla~",
                        column: x => x.AvailableClassTimeId,
                        principalTable: "AvailableClassTimes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentClassTimeSelections_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "AvailableClassTimes",
                columns: new[] { "Id", "Capacity", "DayOfWeekLabel", "EndTime", "InstrumentId", "IsActive", "ReservedCount", "StartTime", "Title" },
                values: new object[,]
                {
                    { 1, 5, "شنبه‌ها", new TimeSpan(0, 17, 0, 0, 0), null, true, 0, new TimeSpan(0, 16, 0, 0, 0), "نوبت عصر شنبه" },
                    { 2, 4, "دوشنبه‌ها", new TimeSpan(0, 18, 30, 0, 0), null, true, 0, new TimeSpan(0, 17, 30, 0, 0), "نوبت عصر دوشنبه" },
                    { 3, 6, "چهارشنبه‌ها", new TimeSpan(0, 11, 30, 0, 0), null, true, 0, new TimeSpan(0, 10, 30, 0, 0), "نوبت صبح چهارشنبه" },
                    { 4, 3, "پنج‌شنبه‌ها", new TimeSpan(0, 16, 0, 0, 0), null, true, 0, new TimeSpan(0, 15, 0, 0, 0), "نوبت عصر پنج‌شنبه" }
                });

            migrationBuilder.InsertData(
                table: "Instruments",
                columns: new[] { "Id", "EnglishName", "ImagePath", "IsActive", "Name", "SortOrder" },
                values: new object[,]
                {
                    { 1, "Violin", "/assets/media/img/instruments/violin-removebg-preview.png", true, "ویولن", 1 },
                    { 2, "Piano", "/assets/media/img/instruments/piano-removebg-preview.png", true, "پیانو", 2 },
                    { 3, "Bass Guitar", "/assets/media/img/instruments/guitar_bass-removebg-preview.png", true, "گیتار باس", 3 },
                    { 4, "Classical Guitar", "/assets/media/img/instruments/guitar-removebg-preview.png", true, "گیتار کلاسیک", 4 },
                    { 5, "Electric Guitar", "/assets/media/img/instruments/electric_guitar-removebg-preview.png", true, "گیتار الکتریک", 5 },
                    { 6, "Organ and Keyboard", "/assets/media/img/instruments/keyboard-removebg-preview.png", true, "ارگ و کیبورد", 6 },
                    { 7, "Santur", null, true, "سنتور", 7 },
                    { 8, "Tar and Setar", null, true, "تار و سه‌تار", 8 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvailableClassTimes_InstrumentId",
                table: "AvailableClassTimes",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_OtpRequestLogs_PhoneNumber_RequestedAt",
                table: "OtpRequestLogs",
                columns: new[] { "PhoneNumber", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OtpVerifications_PhoneNumber_IsUsed_ExpiresAt",
                table: "OtpVerifications",
                columns: new[] { "PhoneNumber", "IsUsed", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentClassTimeSelections_AvailableClassTimeId",
                table: "StudentClassTimeSelections",
                column: "AvailableClassTimeId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentClassTimeSelections_StudentId",
                table: "StudentClassTimeSelections",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentInstruments_InstrumentId",
                table: "StudentInstruments",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentInstruments_StudentId_InstrumentId",
                table: "StudentInstruments",
                columns: new[] { "StudentId", "InstrumentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_PhoneNumber",
                table: "Users",
                column: "PhoneNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_ReferralCode",
                table: "Users",
                column: "ReferralCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_ReferredByUserId",
                table: "Users",
                column: "ReferredByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OtpRequestLogs");

            migrationBuilder.DropTable(
                name: "OtpVerifications");

            migrationBuilder.DropTable(
                name: "StudentClassTimeSelections");

            migrationBuilder.DropTable(
                name: "StudentInstruments");

            migrationBuilder.DropTable(
                name: "AvailableClassTimes");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Instruments");
        }
    }
}
