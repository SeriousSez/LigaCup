using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class UnifiedCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CheckoutRecovery",
                columns: table => new
                {
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    ContactDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    LinkDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    LinkExpiresUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AccessDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    AccessExpiresUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutRecovery", x => x.RegistrationId);
                    table.ForeignKey(
                        name: "FK_CheckoutRecovery_RegistrationFinance_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "RegistrationFinance",
                        principalColumn: "RegistrationId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RegistrationConfirmation",
                columns: table => new
                {
                    TournamentId = table.Column<int>(type: "int", nullable: false),
                    AfterPayment = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrationConfirmation", x => x.TournamentId);
                    table.ForeignKey(
                        name: "FK_RegistrationConfirmation_Tournaments_TournamentId",
                        column: x => x.TournamentId,
                        principalTable: "Tournaments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CheckoutRecovery");

            migrationBuilder.DropTable(
                name: "RegistrationConfirmation");
        }
    }
}
