using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EF validates the temporary Matches copy against the original Teams table before swapping tables.
            migrationBuilder.Sql("CREATE UNIQUE INDEX IX_Liga3D_TeamParent ON Teams (Id, TournamentId);");
            migrationBuilder.Sql("CREATE UNIQUE INDEX IX_Liga3D_Matches ON Matches (Id, TournamentId);");
            migrationBuilder.Sql("CREATE UNIQUE INDEX IX_Liga3D_Groups ON Groups (Id, TournamentId);");
            migrationBuilder.Sql("CREATE UNIQUE INDEX IX_Liga3D_Players ON Players (Id, TeamId);");
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_Teams_AwayTeamId",
                table: "Matches");

            migrationBuilder.DropForeignKey(
                name: "FK_Matches_Teams_HomeTeamId",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_Matches_AwayTeamId",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_Matches_HomeTeamId",
                table: "Matches");

            migrationBuilder.Sql("ALTER TABLE Tournaments ADD COLUMN OrganizationId INTEGER NULL;");
            migrationBuilder.Sql("ALTER TABLE CommandReceipts ADD COLUMN OrganizationId INTEGER NULL;");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Teams_Id_TournamentId",
                table: "Teams",
                columns: new[] { "Id", "TournamentId" });

            migrationBuilder.CreateTable(
                name: "Organizations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    ContactEmail = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Organizations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrganizationMemberships",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrganizationId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Role = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrganizationMemberships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrganizationMemberships_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrganizationMemberships_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO Organizations (Id, Name, Slug, IsActive, CreatedAtUtc, UpdatedAtUtc)
                VALUES (1, 'LigaCup Fodbold', 'ligacup-fodbold', 1, '2026-12-12 00:00:00', '2026-12-12 00:00:00');
                """);
            migrationBuilder.Sql("UPDATE Tournaments SET OrganizationId = 1;");
            migrationBuilder.Sql("UPDATE CommandReceipts SET OrganizationId = 1;");
            migrationBuilder.Sql("""
                INSERT INTO OrganizationMemberships (OrganizationId, UserId, Role, IsActive, CreatedAtUtc, UpdatedAtUtc)
                SELECT 1, Id, CASE Role WHEN 2 THEN 2 WHEN 1 THEN 1 ELSE 0 END,
                       IsActive, CreatedUtc, CreatedUtc FROM Users ORDER BY Id;
                """);
            // Platform privileges are explicitly bootstrapped after legacy roles have been mapped.
            migrationBuilder.Sql("UPDATE Users SET Role = 0 WHERE Role NOT IN (0, 1);");

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_OrganizationId",
                table: "Tournaments",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_Matches_AwayTeamId_TournamentId",
                table: "Matches",
                columns: new[] { "AwayTeamId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_HomeTeamId_TournamentId",
                table: "Matches",
                columns: new[] { "HomeTeamId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_CommandReceipts_OrganizationId",
                table: "CommandReceipts",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMemberships_OrganizationId_UserId",
                table: "OrganizationMemberships",
                columns: new[] { "OrganizationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrganizationMemberships_UserId",
                table: "OrganizationMemberships",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Organizations_Slug",
                table: "Organizations",
                column: "Slug",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_CommandReceipts_Organizations_OrganizationId",
                table: "CommandReceipts",
                column: "OrganizationId",
                principalTable: "Organizations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Teams_AwayTeamId_TournamentId",
                table: "Matches",
                columns: new[] { "AwayTeamId", "TournamentId" },
                principalTable: "Teams",
                principalColumns: new[] { "Id", "TournamentId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Teams_HomeTeamId_TournamentId",
                table: "Matches",
                columns: new[] { "HomeTeamId", "TournamentId" },
                principalTable: "Teams",
                principalColumns: new[] { "Id", "TournamentId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Tournaments_Organizations_OrganizationId",
                table: "Tournaments",
                column: "OrganizationId",
                principalTable: "Organizations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropForeignKey(
                name: "FK_MatchEvents_Matches_MatchId",
                table: "MatchEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_MatchEvents_Teams_TeamId",
                table: "MatchEvents");

            migrationBuilder.DropIndex(
                name: "IX_Teams_GroupId",
                table: "Teams");

            migrationBuilder.DropIndex(
                name: "IX_Matches_GroupId",
                table: "Matches");

            migrationBuilder.DropIndex(
                name: "IX_MatchEvents_MatchId",
                table: "MatchEvents");

            migrationBuilder.DropIndex(
                name: "IX_MatchEvents_PlayerId",
                table: "MatchEvents");

            migrationBuilder.DropIndex(
                name: "IX_MatchEvents_TeamId",
                table: "MatchEvents");

            migrationBuilder.Sql("ALTER TABLE MatchEvents ADD COLUMN TournamentId INTEGER NULL;");
            migrationBuilder.Sql("UPDATE MatchEvents SET TournamentId = (SELECT TournamentId FROM Matches WHERE Matches.Id = MatchEvents.MatchId);");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Players_Id_TeamId",
                table: "Players",
                columns: new[] { "Id", "TeamId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Matches_Id_TournamentId",
                table: "Matches",
                columns: new[] { "Id", "TournamentId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Groups_Id_TournamentId",
                table: "Groups",
                columns: new[] { "Id", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Teams_GroupId_TournamentId",
                table: "Teams",
                columns: new[] { "GroupId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_GroupId_TournamentId",
                table: "Matches",
                columns: new[] { "GroupId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchEvents_MatchId_TournamentId",
                table: "MatchEvents",
                columns: new[] { "MatchId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchEvents_PlayerId_TeamId",
                table: "MatchEvents",
                columns: new[] { "PlayerId", "TeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchEvents_TeamId_TournamentId",
                table: "MatchEvents",
                columns: new[] { "TeamId", "TournamentId" });

            migrationBuilder.AddForeignKey(
                name: "FK_MatchEvents_Matches_MatchId_TournamentId",
                table: "MatchEvents",
                columns: new[] { "MatchId", "TournamentId" },
                principalTable: "Matches",
                principalColumns: new[] { "Id", "TournamentId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MatchEvents_Players_PlayerId_TeamId",
                table: "MatchEvents",
                columns: new[] { "PlayerId", "TeamId" },
                principalTable: "Players",
                principalColumns: new[] { "Id", "TeamId" });

            migrationBuilder.AddForeignKey(
                name: "FK_MatchEvents_Teams_TeamId_TournamentId",
                table: "MatchEvents",
                columns: new[] { "TeamId", "TournamentId" },
                principalTable: "Teams",
                principalColumns: new[] { "Id", "TournamentId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_Groups_GroupId_TournamentId",
                table: "Matches",
                columns: new[] { "GroupId", "TournamentId" },
                principalTable: "Groups",
                principalColumns: new[] { "Id", "TournamentId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Teams_Groups_GroupId_TournamentId",
                table: "Teams",
                columns: new[] { "GroupId", "TournamentId" },
                principalTable: "Groups",
                principalColumns: new[] { "Id", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_FirstHomeTeamId_Id",
                table: "Tournaments",
                columns: new[] { "FirstHomeTeamId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Tournaments_Teams_FirstHomeTeamId_Id",
                table: "Tournaments",
                columns: new[] { "FirstHomeTeamId", "Id" },
                principalTable: "Teams",
                principalColumns: new[] { "Id", "TournamentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the verified pre-upgrade backup to roll back organization ownership.");
    }
}
