using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ParticipantAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmailKey",
                table: "Users",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirstName",
                table: "Users",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastName",
                table: "Users",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "Users",
                type: "TEXT",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerifiedUtc",
                table: "Users",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActiveTeamCategory",
                table: "RegisteredTeams",
                type: "TEXT",
                maxLength: 48,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ManagedTeamId",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProfileSnapshot",
                table: "RegisteredTeams",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmittedById",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountTokens",
                columns: table => new
                {
                    Digest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Purpose = table.Column<int>(type: "INTEGER", nullable: false),
                    Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    IssuedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountTokens", x => x.Digest);
                    table.ForeignKey(
                        name: "FK_AccountTokens_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ManagedTeams",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Club = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Country = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                    BirthYear = table.Column<int>(type: "INTEGER", nullable: false),
                    PlayingFormat = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    Level = table.Column<string>(type: "TEXT", maxLength: 60, nullable: true),
                    SquadSize = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ModifiedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ArchivedUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreationKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedTeams", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProfileRevisions",
                columns: table => new
                {
                    ManagedTeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    ActorId = table.Column<int>(type: "INTEGER", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Snapshot = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileRevisions", x => new { x.ManagedTeamId, x.Version });
                    table.ForeignKey(
                        name: "FK_ProfileRevisions_ManagedTeams_ManagedTeamId",
                        column: x => x.ManagedTeamId,
                        principalTable: "ManagedTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfileRevisions_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TeamMemberships",
                columns: table => new
                {
                    ManagedTeamId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    Role = table.Column<int>(type: "INTEGER", nullable: false),
                    JoinedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeamMemberships", x => new { x.ManagedTeamId, x.UserId });
                    table.ForeignKey(
                        name: "FK_TeamMemberships_ManagedTeams_ManagedTeamId",
                        column: x => x.ManagedTeamId,
                        principalTable: "ManagedTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeamMemberships_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_EmailKey",
                table: "Users",
                column: "EmailKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_ActiveTeamCategory",
                table: "RegisteredTeams",
                column: "ActiveTeamCategory",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_ManagedTeamId",
                table: "RegisteredTeams",
                column: "ManagedTeamId");

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_SubmittedById",
                table: "RegisteredTeams",
                column: "SubmittedById");

            migrationBuilder.CreateIndex(
                name: "IX_AccountTokens_UserId_Purpose_IssuedUtc",
                table: "AccountTokens",
                columns: new[] { "UserId", "Purpose", "IssuedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagedTeams_CreationKey",
                table: "ManagedTeams",
                column: "CreationKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfileRevisions_ActorId",
                table: "ProfileRevisions",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_TeamMemberships_UserId",
                table: "TeamMemberships",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RegisteredTeams_ManagedTeams_ManagedTeamId",
                table: "RegisteredTeams",
                column: "ManagedTeamId",
                principalTable: "ManagedTeams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RegisteredTeams_Users_SubmittedById",
                table: "RegisteredTeams",
                column: "SubmittedById",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RegisteredTeams_ManagedTeams_ManagedTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropForeignKey(
                name: "FK_RegisteredTeams_Users_SubmittedById",
                table: "RegisteredTeams");

            migrationBuilder.DropTable(
                name: "AccountTokens");

            migrationBuilder.DropTable(
                name: "ProfileRevisions");

            migrationBuilder.DropTable(
                name: "TeamMemberships");

            migrationBuilder.DropTable(
                name: "ManagedTeams");

            migrationBuilder.DropIndex(
                name: "IX_Users_EmailKey",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_ActiveTeamCategory",
                table: "RegisteredTeams");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_ManagedTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_SubmittedById",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "EmailKey",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "FirstName",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LastName",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "VerifiedUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ActiveTeamCategory",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "ManagedTeamId",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "ProfileSnapshot",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "SubmittedById",
                table: "RegisteredTeams");
        }
    }
}
