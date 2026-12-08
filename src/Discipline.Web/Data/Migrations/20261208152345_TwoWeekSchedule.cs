using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Discipline.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class TwoWeekSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ScheduleAnchor",
                table: "Programs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScheduleWeeks",
                table: "Programs",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ScheduleAnchor",
                table: "Programs");

            migrationBuilder.DropColumn(
                name: "ScheduleWeeks",
                table: "Programs");
        }
    }
}
