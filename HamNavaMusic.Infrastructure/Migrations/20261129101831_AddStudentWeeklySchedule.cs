using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentWeeklySchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WeeklyScheduleId",
                table: "ClassSessions",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StudentWeeklySchedules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentId = table.Column<int>(type: "integer", nullable: false),
                    TeacherId = table.Column<int>(type: "integer", nullable: false),
                    InstrumentId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: true),
                    RoomId = table.Column<int>(type: "integer", nullable: true),
                    TeacherAvailabilityId = table.Column<int>(type: "integer", nullable: true),
                    DayOfWeek = table.Column<int>(type: "integer", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentWeeklySchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_Instruments_InstrumentId",
                        column: x => x.InstrumentId,
                        principalTable: "Instruments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_StudentEnrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "StudentEnrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_TeacherAvailabilities_TeacherAvailab~",
                        column: x => x.TeacherAvailabilityId,
                        principalTable: "TeacherAvailabilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentWeeklySchedules_Users_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassSessions_WeeklyScheduleId",
                table: "ClassSessions",
                column: "WeeklyScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_EnrollmentId_IsActive",
                table: "StudentWeeklySchedules",
                columns: new[] { "EnrollmentId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_InstrumentId",
                table: "StudentWeeklySchedules",
                column: "InstrumentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_RoomId",
                table: "StudentWeeklySchedules",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_StudentId_IsActive",
                table: "StudentWeeklySchedules",
                columns: new[] { "StudentId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_TeacherAvailabilityId",
                table: "StudentWeeklySchedules",
                column: "TeacherAvailabilityId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentWeeklySchedules_TeacherId_DayOfWeek_IsActive",
                table: "StudentWeeklySchedules",
                columns: new[] { "TeacherId", "DayOfWeek", "IsActive" });

            migrationBuilder.AddForeignKey(
                name: "FK_ClassSessions_StudentWeeklySchedules_WeeklyScheduleId",
                table: "ClassSessions",
                column: "WeeklyScheduleId",
                principalTable: "StudentWeeklySchedules",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClassSessions_StudentWeeklySchedules_WeeklyScheduleId",
                table: "ClassSessions");

            migrationBuilder.DropTable(
                name: "StudentWeeklySchedules");

            migrationBuilder.DropIndex(
                name: "IX_ClassSessions_WeeklyScheduleId",
                table: "ClassSessions");

            migrationBuilder.DropColumn(
                name: "WeeklyScheduleId",
                table: "ClassSessions");
        }
    }
}
