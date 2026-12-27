using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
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
                    RegistrationId = table.Column<int>(type: "INTEGER", nullable: false),
                    ContactDigest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    LinkDigest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    LinkExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AccessDigest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    AccessExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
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
                });

            migrationBuilder.CreateTable(
                name: "RegistrationConfirmation",
                columns: table => new
                {
                    TournamentId = table.Column<int>(type: "INTEGER", nullable: false),
                    AfterPayment = table.Column<bool>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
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
                });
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
