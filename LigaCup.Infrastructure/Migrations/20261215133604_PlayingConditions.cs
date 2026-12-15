using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlayingConditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Environment",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequireSurface",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Surfaces",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Environment",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "RequireSurface",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Surfaces",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Environment",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "RequireSurface",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "Surfaces",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "Environment",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "RequireSurface",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "Surfaces",
                table: "Listings");
        }
    }
}
