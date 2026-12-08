using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Discipline.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class CardioBodyWeight : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ActualDistanceMi",
                table: "SessionSets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TargetDistanceMi",
                table: "SessionSets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceMi",
                table: "LiftTracks",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceMi",
                table: "Goals",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceIncrementMi",
                table: "DayExercises",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceMi",
                table: "DayExercises",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MaxDistanceMi",
                table: "DayExercises",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BodyWeights",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    WeightLb = table.Column<decimal>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 10, nullable: false),
                    Hidden = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BodyWeights", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BodyWeights_AtUtc",
                table: "BodyWeights",
                column: "AtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BodyWeights");

            migrationBuilder.DropColumn(
                name: "ActualDistanceMi",
                table: "SessionSets");

            migrationBuilder.DropColumn(
                name: "TargetDistanceMi",
                table: "SessionSets");

            migrationBuilder.DropColumn(
                name: "DistanceMi",
                table: "LiftTracks");

            migrationBuilder.DropColumn(
                name: "DistanceMi",
                table: "Goals");

            migrationBuilder.DropColumn(
                name: "DistanceIncrementMi",
                table: "DayExercises");

            migrationBuilder.DropColumn(
                name: "DistanceMi",
                table: "DayExercises");

            migrationBuilder.DropColumn(
                name: "MaxDistanceMi",
                table: "DayExercises");
        }
    }
}
