using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TeamDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "BirthYear",
                table: "ManagedTeams",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<string>(
                name: "AgeGroup",
                table: "ManagedTeams",
                type: "TEXT",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "ManagedTeams",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Locality",
                table: "ManagedTeams",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationName",
                table: "ManagedTeams",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "ManagedTeams",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlaceId",
                table: "ManagedTeams",
                type: "TEXT",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeamType",
                table: "ManagedTeams",
                type: "TEXT",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AgeGroup",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "Locality",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "LocationName",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "PlaceId",
                table: "ManagedTeams");

            migrationBuilder.DropColumn(
                name: "TeamType",
                table: "ManagedTeams");

            migrationBuilder.AlterColumn<int>(
                name: "BirthYear",
                table: "ManagedTeams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);
        }
    }
}
