using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FlexibleParticipation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SquadSize",
                table: "Teams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Source",
                table: "Registrations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CorrectedPlayerCount",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlayerCount",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingModel",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UnitPriceMinor",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "InheritSquadLimit",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "PricingModel",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SquadLimit",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultPricingModel",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DefaultSquadLimit",
                table: "Listings",
                type: "INTEGER",
                nullable: true);

            // Legacy positive prices were always per team. Never reprice from today's category.
            migrationBuilder.Sql("UPDATE Listings SET DefaultPricingModel = 1 WHERE DefaultFeeMinor > 0");
            migrationBuilder.Sql("UPDATE ParticipationOffering SET PricingModel = 1 WHERE FeeMinor > 0");
            migrationBuilder.Sql("UPDATE RegisteredTeams SET PricingModel = 1, UnitPriceMinor = FeeMinor WHERE FeeMinor > 0");
            migrationBuilder.Sql("UPDATE Registrations SET Source = 1 WHERE Id IN (SELECT e.RegistrationId FROM RegisteredTeams e JOIN AllocationChange h ON h.RegisteredTeamId = e.Id WHERE h.Action = 'manual')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SquadSize",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "CorrectedPlayerCount",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "PlayerCount",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "PricingModel",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "UnitPriceMinor",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "InheritSquadLimit",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "PricingModel",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "SquadLimit",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "DefaultPricingModel",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "DefaultSquadLimit",
                table: "Listings");
        }
    }
}
