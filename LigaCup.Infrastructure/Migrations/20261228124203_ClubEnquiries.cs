using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LigaCup.Infrastructure.Migrations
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
                type: "TEXT",
                maxLength: 24,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Enquiries",
                columns: table => new
                {
                    Reference = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    OrganizationId = table.Column<int>(type: "INTEGER", nullable: false),
                    RequestDigest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ContentDigest = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    Club = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    Area = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PreferredDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Teams = table.Column<int>(type: "INTEGER", nullable: true),
                    Ages = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    Format = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                    Message = table.Column<string>(type: "TEXT", maxLength: 3000, nullable: true),
                    Language = table.Column<string>(type: "TEXT", maxLength: 2, nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    UpdatedById = table.Column<int>(type: "INTEGER", nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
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
                });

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
