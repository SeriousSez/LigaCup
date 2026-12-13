using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class IndependentTournamentContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "TournamentDefault",
                table: "Contacts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TournamentEligible",
                table: "Contacts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
            // Previously every public General (0) or Tournament (1) address was an inherited option.
            // Active and Verified still gate every public response and selection.
            migrationBuilder.Sql("UPDATE Contacts SET TournamentEligible = 1, TournamentDefault = 1 WHERE IsPublic = 1 AND Purpose IN (0, 1)");
            migrationBuilder.Sql("UPDATE Contacts SET IsPublic = 0, PrimaryPublic = 0 WHERE Purpose <> 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old schema cannot express independent visibility. Never widen exposure on downgrade.
            migrationBuilder.Sql("UPDATE Contacts SET IsPublic = CASE WHEN TournamentDefault = 1 AND TournamentEligible = 1 AND (Purpose = 1 OR (Purpose = 0 AND IsPublic = 1)) THEN 1 ELSE 0 END");
            migrationBuilder.Sql("UPDATE Contacts SET PrimaryPublic = 0 WHERE IsPublic = 0");
            migrationBuilder.DropColumn(
                name: "TournamentDefault",
                table: "Contacts");

            migrationBuilder.DropColumn(
                name: "TournamentEligible",
                table: "Contacts");
        }
    }
}
