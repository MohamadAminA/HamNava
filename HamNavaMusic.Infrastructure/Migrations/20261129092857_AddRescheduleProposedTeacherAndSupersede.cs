using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HamNavaMusic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRescheduleProposedTeacherAndSupersede : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProposedTeacherId",
                table: "StudentRequests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupersededByRequestId",
                table: "StudentRequests",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentRequests_ProposedTeacherId",
                table: "StudentRequests",
                column: "ProposedTeacherId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudentRequests_Users_ProposedTeacherId",
                table: "StudentRequests",
                column: "ProposedTeacherId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentRequests_Users_ProposedTeacherId",
                table: "StudentRequests");

            migrationBuilder.DropIndex(
                name: "IX_StudentRequests_ProposedTeacherId",
                table: "StudentRequests");

            migrationBuilder.DropColumn(
                name: "ProposedTeacherId",
                table: "StudentRequests");

            migrationBuilder.DropColumn(
                name: "SupersededByRequestId",
                table: "StudentRequests");
        }
    }
}
