using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class OrganizerRegistrationManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Logical restores can inherit a legacy database default. Pin the new text columns explicitly.
            migrationBuilder.Sql("ALTER TABLE `RegisteredTeams` ADD COLUMN `OriginalCategory` varchar(120) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NULL");

            migrationBuilder.Sql("ALTER TABLE `RegisteredTeams` ADD COLUMN `OriginalName` varchar(120) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NULL");

            migrationBuilder.AddColumn<long>(
                name: "QueueTicket",
                table: "RegisteredTeams",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql("ALTER TABLE `AllocationChange` ADD COLUMN `Action` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NULL");

            migrationBuilder.AddColumn<int>(
                name: "ActorId",
                table: "AllocationChange",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("ALTER TABLE `AllocationChange` ADD COLUMN `Detail` varchar(1000) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin NULL");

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
