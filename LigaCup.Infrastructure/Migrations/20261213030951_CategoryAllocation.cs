using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CategoryAllocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_OfferingId",
                table: "RegisteredTeams");

            migrationBuilder.AddColumn<int>(
                name: "Allocation",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiresUtc",
                table: "RegisteredTeams",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InitiallyWaiting",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OfferKeyHash",
                table: "RegisteredTeams",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReservedUtc",
                table: "RegisteredTeams",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SportingTeamId",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InheritWaitingLimit",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "OfferMinutes",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WaitingLimit",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WaitingList",
                table: "ParticipationOffering",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultOfferMinutes",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1440);

            migrationBuilder.AddColumn<int>(
                name: "DefaultWaitingLimit",
                table: "Listings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DefaultWaitingList",
                table: "Listings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AllocationChange",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RegisteredTeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllocationChange", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AllocationChange_RegisteredTeams_RegisteredTeamId",
                        column: x => x.RegisteredTeamId,
                        principalTable: "RegisteredTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_OfferKeyHash",
                table: "RegisteredTeams",
                column: "OfferKeyHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_OfferingId_Allocation_ExpiresUtc",
                table: "RegisteredTeams",
                columns: new[] { "OfferingId", "Allocation", "ExpiresUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_SportingTeamId",
                table: "RegisteredTeams",
                column: "SportingTeamId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AllocationChange_RegisteredTeamId",
                table: "AllocationChange",
                column: "RegisteredTeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_RegisteredTeams_Teams_SportingTeamId",
                table: "RegisteredTeams",
                column: "SportingTeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
            migrationBuilder.Sql("""
                UPDATE RegisteredTeams SET Allocation = (
                    SELECT CASE Status WHEN 1 THEN 3 WHEN 2 THEN 4 WHEN 3 THEN 5 ELSE 0 END
                    FROM Registrations WHERE Id = RegisteredTeams.RegistrationId);
                """);
            migrationBuilder.Sql("""
                INSERT INTO AllocationChange (RegisteredTeamId, Status, AtUtc)
                SELECT e.Id, e.Allocation, r.ModifiedUtc FROM RegisteredTeams e JOIN Registrations r ON r.Id = e.RegistrationId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RegisteredTeams_Teams_SportingTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropTable(
                name: "AllocationChange");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_OfferKeyHash",
                table: "RegisteredTeams");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_OfferingId_Allocation_ExpiresUtc",
                table: "RegisteredTeams");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_SportingTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "Allocation",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "ExpiresUtc",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "InitiallyWaiting",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "OfferKeyHash",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "ReservedUtc",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "SportingTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "InheritWaitingLimit",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "OfferMinutes",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "WaitingLimit",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "WaitingList",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "DefaultOfferMinutes",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "DefaultWaitingLimit",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "DefaultWaitingList",
                table: "Listings");

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_OfferingId",
                table: "RegisteredTeams",
                column: "OfferingId");
        }
    }
}
