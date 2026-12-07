using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Discipline.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class WeekSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FixedDays",
                table: "Programs",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "ScheduleMode",
                table: "Programs",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FixedDays",
                table: "Programs");

            migrationBuilder.DropColumn(
                name: "ScheduleMode",
                table: "Programs");
        }
    }
}
