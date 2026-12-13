using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OrganizerRegistrationManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OriginalCategory",
                table: "RegisteredTeams",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalName",
                table: "RegisteredTeams",
                type: "TEXT",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "QueueTicket",
                table: "RegisteredTeams",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Action",
                table: "AllocationChange",
                type: "TEXT",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ActorId",
                table: "AllocationChange",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "AllocationChange",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredTeams_QueueTicket",
                table: "RegisteredTeams",
                column: "QueueTicket");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RegisteredTeams_QueueTicket",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "OriginalCategory",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "OriginalName",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "QueueTicket",
                table: "RegisteredTeams");

            migrationBuilder.DropColumn(
                name: "Action",
                table: "AllocationChange");

            migrationBuilder.DropColumn(
                name: "ActorId",
                table: "AllocationChange");

            migrationBuilder.DropColumn(
                name: "Detail",
                table: "AllocationChange");
        }
    }
}
