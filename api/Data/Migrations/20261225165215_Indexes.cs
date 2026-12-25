using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bpm.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Indexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_LeaveRecords_CancelCaseId",
                table: "LeaveRecords",
                column: "CancelCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_FormId_Status_ApplicantId",
                table: "Cases",
                columns: new[] { "FormId", "Status", "ApplicantId" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseNodes_AssigneeId_CaseId",
                table: "CaseNodes",
                columns: new[] { "AssigneeId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseNodes_CompletedById_CaseId",
                table: "CaseNodes",
                columns: new[] { "CompletedById", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseNodes_RoleId_CaseId",
                table: "CaseNodes",
                columns: new[] { "RoleId", "CaseId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaveRecords_CancelCaseId",
                table: "LeaveRecords");

            migrationBuilder.DropIndex(
                name: "IX_Cases_FormId_Status_ApplicantId",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_CaseNodes_AssigneeId_CaseId",
                table: "CaseNodes");

            migrationBuilder.DropIndex(
                name: "IX_CaseNodes_CompletedById_CaseId",
                table: "CaseNodes");

            migrationBuilder.DropIndex(
                name: "IX_CaseNodes_RoleId_CaseId",
                table: "CaseNodes");
        }
    }
}
