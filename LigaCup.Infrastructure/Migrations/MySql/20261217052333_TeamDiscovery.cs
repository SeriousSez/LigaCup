using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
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
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "AgeGroup",
                table: "ManagedTeams",
                type: "varchar(8)",
                maxLength: 8,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "ManagedTeams",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Locality",
                table: "ManagedTeams",
                type: "varchar(120)",
                maxLength: 120,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<string>(
                name: "LocationName",
                table: "ManagedTeams",
                type: "varchar(120)",
                maxLength: 120,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "ManagedTeams",
                type: "double",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlaceId",
                table: "ManagedTeams",
                type: "varchar(512)",
                maxLength: 512,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<string>(
                name: "TeamType",
                table: "ManagedTeams",
                type: "varchar(10)",
                maxLength: 10,
                nullable: true,
                collation: "utf8mb4_0900_bin");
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
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
