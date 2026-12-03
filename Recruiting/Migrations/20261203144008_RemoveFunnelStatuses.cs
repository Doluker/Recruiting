using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Recruiting.Migrations
{
    /// <inheritdoc />
    public partial class RemoveFunnelStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "Applications_ApplicationStatusId_fkey",
                table: "Applications");

            migrationBuilder.DropTable(
                name: "FunnelStatuses");

            migrationBuilder.DropIndex(
                name: "IX_Applications_ApplicationStatusId",
                table: "Applications");

            migrationBuilder.DropIndex(
                name: "IX_Applications_Vacancy",
                table: "Applications");

            migrationBuilder.DropColumn(
                name: "ApplicationStatusId",
                table: "Applications");

            migrationBuilder.CreateIndex(
                name: "IX_Applications_Vacancy",
                table: "Applications",
                column: "VacancyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Applications_Vacancy",
                table: "Applications");

            migrationBuilder.AddColumn<int>(
                name: "ApplicationStatusId",
                table: "Applications",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FunnelStatuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("FunnelStatuses_pkey", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Applications_ApplicationStatusId",
                table: "Applications",
                column: "ApplicationStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_Applications_Vacancy",
                table: "Applications",
                columns: new[] { "VacancyId", "ApplicationStatusId" });

            migrationBuilder.AddForeignKey(
                name: "Applications_ApplicationStatusId_fkey",
                table: "Applications",
                column: "ApplicationStatusId",
                principalTable: "FunnelStatuses",
                principalColumn: "Id");
        }
    }
}
