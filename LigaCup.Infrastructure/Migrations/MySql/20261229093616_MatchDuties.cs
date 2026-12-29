using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class MatchDuties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Duties",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TournamentId = table.Column<int>(type: "int", nullable: false),
                    Email = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false, collation: "utf8mb4_0900_bin"),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    Digest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    ExpiresUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RevokedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AcceptedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Entire = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Language = table.Column<string>(type: "varchar(2)", maxLength: 2, nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Duties", x => x.Id);
                    table.UniqueConstraint("AK_Duties_Id_TournamentId", x => new { x.Id, x.TournamentId });
                    table.ForeignKey(
                        name: "FK_Duties_Tournaments_TournamentId",
                        column: x => x.TournamentId,
                        principalTable: "Tournaments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Duties_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SportingEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    TournamentId = table.Column<int>(type: "int", nullable: false),
                    MatchId = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    DutyId = table.Column<int>(type: "int", nullable: true),
                    DutyVersion = table.Column<int>(type: "int", nullable: true),
                    Command = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false, collation: "utf8mb4_0900_bin"),
                    Operation = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false, collation: "utf8mb4_0900_bin"),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Before = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_0900_bin"),
                    After = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SportingEntries", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DutyFixture",
                columns: table => new
                {
                    MatchDutyId = table.Column<int>(type: "int", nullable: false),
                    MatchId = table.Column<int>(type: "int", nullable: false),
                    TournamentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DutyFixture", x => new { x.MatchDutyId, x.MatchId });
                    table.ForeignKey(
                        name: "FK_DutyFixture_Duties_MatchDutyId_TournamentId",
                        columns: x => new { x.MatchDutyId, x.TournamentId },
                        principalTable: "Duties",
                        principalColumns: new[] { "Id", "TournamentId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DutyFixture_Matches_MatchId_TournamentId",
                        columns: x => new { x.MatchId, x.TournamentId },
                        principalTable: "Matches",
                        principalColumns: new[] { "Id", "TournamentId" },
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DutyPitch",
                columns: table => new
                {
                    MatchDutyId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "varchar(62)", maxLength: 62, nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DutyPitch", x => new { x.MatchDutyId, x.Code });
                    table.ForeignKey(
                        name: "FK_DutyPitch_Duties_MatchDutyId",
                        column: x => x.MatchDutyId,
                        principalTable: "Duties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Duties_Digest",
                table: "Duties",
                column: "Digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Duties_TournamentId_Email",
                table: "Duties",
                columns: new[] { "TournamentId", "Email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Duties_UserId_TournamentId",
                table: "Duties",
                columns: new[] { "UserId", "TournamentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DutyFixture_MatchDutyId_TournamentId",
                table: "DutyFixture",
                columns: new[] { "MatchDutyId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DutyFixture_MatchId_TournamentId",
                table: "DutyFixture",
                columns: new[] { "MatchId", "TournamentId" });

            migrationBuilder.CreateIndex(
                name: "IX_SportingEntries_OrganizationId_TournamentId_Id",
                table: "SportingEntries",
                columns: new[] { "OrganizationId", "TournamentId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DutyFixture");

            migrationBuilder.DropTable(
                name: "DutyPitch");

            migrationBuilder.DropTable(
                name: "SportingEntries");

            migrationBuilder.DropTable(
                name: "Duties");
        }
    }
}
