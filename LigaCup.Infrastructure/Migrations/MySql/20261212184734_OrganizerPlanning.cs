using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class OrganizerPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "InheritCapacity",
                table: "ParticipationOffering",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "InheritFee",
                table: "ParticipationOffering",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PreparedCompetition",
                table: "ParticipationOffering",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PitchLabel",
                table: "Matches",
                type: "varchar(60)",
                maxLength: 60,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<int>(
                name: "DefaultCapacity",
                table: "Listings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DefaultCurrency",
                table: "Listings",
                type: "varchar(3)",
                maxLength: 3,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<int>(
                name: "DefaultFeeMinor",
                table: "Listings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SelectedPitches",
                table: "Listings",
                type: "longtext",
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.AddColumn<int>(
                name: "VenueVersionId",
                table: "Listings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WizardStep",
                table: "Listings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Venues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    Archived = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Venues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Venues_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "VenueVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    VenueId = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VenueVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VenueVersions_Venues_VenueId",
                        column: x => x.VenueId,
                        principalTable: "Venues",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_VenueVersionId",
                table: "Listings",
                column: "VenueVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_VenueVersions_VenueId_Version",
                table: "VenueVersions",
                columns: new[] { "VenueId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Venues_OrganizationId",
                table: "Venues",
                column: "OrganizationId");

            migrationBuilder.AddForeignKey(
                name: "FK_Listings_VenueVersions_VenueVersionId",
                table: "Listings",
                column: "VenueVersionId",
                principalTable: "VenueVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Listings_VenueVersions_VenueVersionId",
                table: "Listings");

            migrationBuilder.DropTable(
                name: "VenueVersions");

            migrationBuilder.DropTable(
                name: "Venues");

            migrationBuilder.DropIndex(
                name: "IX_Listings_VenueVersionId",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "InheritCapacity",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "InheritFee",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "PreparedCompetition",
                table: "ParticipationOffering");

            migrationBuilder.DropColumn(
                name: "PitchLabel",
                table: "Matches");

            migrationBuilder.DropColumn(
                name: "DefaultCapacity",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "DefaultCurrency",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "DefaultFeeMinor",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "SelectedPitches",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "VenueVersionId",
                table: "Listings");

            migrationBuilder.DropColumn(
                name: "WizardStep",
                table: "Listings");
        }
    }
}
