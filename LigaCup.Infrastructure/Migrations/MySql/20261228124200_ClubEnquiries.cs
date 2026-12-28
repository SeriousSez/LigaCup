using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ClubEnquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EnquiryReference",
                table: "Notification",
                type: "varchar(24)",
                maxLength: 24,
                nullable: true,
                collation: "utf8mb4_0900_bin");

            migrationBuilder.CreateTable(
                name: "Enquiries",
                columns: table => new
                {
                    Reference = table.Column<string>(type: "varchar(24)", maxLength: 24, nullable: false, collation: "utf8mb4_0900_bin"),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    RequestDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    ContentDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    Type = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false, collation: "utf8mb4_0900_bin"),
                    Club = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false, collation: "utf8mb4_0900_bin"),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false, collation: "utf8mb4_0900_bin"),
                    Email = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false, collation: "utf8mb4_0900_bin"),
                    Phone = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true, collation: "utf8mb4_0900_bin"),
                    Area = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true, collation: "utf8mb4_0900_bin"),
                    PreferredDate = table.Column<DateTime>(type: "date", nullable: true),
                    Teams = table.Column<int>(type: "int", nullable: true),
                    Ages = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: true, collation: "utf8mb4_0900_bin"),
                    Format = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: true, collation: "utf8mb4_0900_bin"),
                    Message = table.Column<string>(type: "varchar(3000)", maxLength: 3000, nullable: true, collation: "utf8mb4_0900_bin"),
                    Language = table.Column<string>(type: "varchar(2)", maxLength: 2, nullable: false, collation: "utf8mb4_0900_bin"),
                    CreatedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    UpdatedById = table.Column<int>(type: "int", nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enquiries", x => x.Reference);
                    table.ForeignKey(
                        name: "FK_Enquiries_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Notification_EnquiryReference",
                table: "Notification",
                column: "EnquiryReference");

            migrationBuilder.CreateIndex(
                name: "IX_Enquiries_OrganizationId_ContentDigest_CreatedUtc",
                table: "Enquiries",
                columns: new[] { "OrganizationId", "ContentDigest", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Enquiries_OrganizationId_CreatedUtc",
                table: "Enquiries",
                columns: new[] { "OrganizationId", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Enquiries_OrganizationId_RequestDigest",
                table: "Enquiries",
                columns: new[] { "OrganizationId", "RequestDigest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Enquiries_OrganizationId_Status_CreatedUtc",
                table: "Enquiries",
                columns: new[] { "OrganizationId", "Status", "CreatedUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Enquiries");

            migrationBuilder.DropIndex(
                name: "IX_Notification_EnquiryReference",
                table: "Notification");

            migrationBuilder.DropColumn(
                name: "EnquiryReference",
                table: "Notification");
        }
    }
}
