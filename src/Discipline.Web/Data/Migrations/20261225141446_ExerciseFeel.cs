using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Discipline.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ExerciseFeel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Feel",
                table: "SessionExercises",
                type: "TEXT",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Feel",
                table: "SessionExercises");
        }
    }
}
