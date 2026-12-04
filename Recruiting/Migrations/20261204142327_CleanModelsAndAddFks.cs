using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruiting.Migrations
{
    /// <inheritdoc />
    public partial class CleanModelsAndAddFks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "ParseJobs");

            migrationBuilder.DropColumn(
                name: "RejectReason",
                table: "Applications");

            migrationBuilder.CreateIndex(
                name: "IX_ParseJobs_VacancyId",
                table: "ParseJobs",
                column: "VacancyId");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_SourceId",
                table: "Candidates",
                column: "SourceId");

            migrationBuilder.AddForeignKey(
                name: "ParseJobs_VacancyId_fkey",
                table: "ParseJobs",
                column: "VacancyId",
                principalTable: "Vacancies",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "ParseJobs_VacancyId_fkey",
                table: "ParseJobs");

            migrationBuilder.DropIndex(
                name: "IX_ParseJobs_VacancyId",
                table: "ParseJobs");

            migrationBuilder.DropIndex(
                name: "IX_Candidates_SourceId",
                table: "Candidates");

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "ParseJobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectReason",
                table: "Applications",
                type: "text",
                nullable: true);
        }
    }
}
