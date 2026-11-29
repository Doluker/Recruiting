using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recruiting.Migrations
{
    /// <inheritdoc />
    public partial class AddVacancyIdToParseJob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Id",
                table: "ParseJobStatuses",
                type: "integer",
                nullable: false,
                defaultValueSql: "nextval('\"ParseJobStatuses_Id_seq\"'::regclass)",
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValueSql: "nextval('\"ParceJobStatuses_Id_seq\"'::regclass)");

            migrationBuilder.AddColumn<int>(
                name: "VacancyId",
                table: "ParseJobs",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VacancyId",
                table: "ParseJobs");

            migrationBuilder.AlterColumn<int>(
                name: "Id",
                table: "ParseJobStatuses",
                type: "integer",
                nullable: false,
                defaultValueSql: "nextval('\"ParceJobStatuses_Id_seq\"'::regclass)",
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValueSql: "nextval('\"ParseJobStatuses_Id_seq\"'::regclass)");
        }
    }
}
