using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace LigaCup.Infrastructure.Migrations.MySql
{
    /// <inheritdoc />
    public partial class SharedPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MerchantConfiguration",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    Realm = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    Onboarding = table.Column<int>(type: "int", nullable: false),
                    Active = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Provider = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false, collation: "utf8mb4_0900_bin"),
                    Merchant = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false, collation: "utf8mb4_0900_bin"),
                    Methods = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false, collation: "utf8mb4_0900_bin"),
                    Currencies = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false, collation: "utf8mb4_0900_bin"),
                    CredentialReference = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: true, collation: "utf8mb4_0900_bin"),
                    SigningKeyReference = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: true, collation: "utf8mb4_0900_bin"),
                    Callback = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false, collation: "utf8mb4_0900_bin"),
                    ReservationMinutes = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantConfiguration", x => x.Id);
                    table.CheckConstraint("CK_Merchant_Minutes", "ReservationMinutes BETWEEN 1 AND 1440");
                    table.ForeignKey(
                        name: "FK_MerchantConfiguration_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RegistrationFinance",
                columns: table => new
                {
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    Realm = table.Column<int>(type: "int", nullable: false),
                    GuestDigest = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrationFinance", x => x.RegistrationId);
                    table.ForeignKey(
                        name: "FK_RegistrationFinance_Registrations_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "Registrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SimulatedResult",
                columns: table => new
                {
                    ProviderKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    ProviderReference = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    Merchant = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false, collation: "utf8mb4_0900_bin"),
                    Realm = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false, collation: "utf8mb4_0900_bin"),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SimulatedResult", x => x.ProviderKey);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentAttempt",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    OpenRegistrationId = table.Column<int>(type: "int", nullable: true),
                    ConfigurationId = table.Column<int>(type: "int", nullable: false),
                    ProviderReference = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    CheckoutToken = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false, collation: "utf8mb4_0900_bin"),
                    Revision = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    Currency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false, collation: "utf8mb4_0900_bin"),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    ReviewReason = table.Column<string>(type: "varchar(48)", maxLength: 48, nullable: true, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAttempt", x => x.Id);
                    table.UniqueConstraint("AK_PaymentAttempt_Id_RegistrationId", x => new { x.Id, x.RegistrationId });
                    table.CheckConstraint("CK_Attempt_Amount", "AmountMinor BETWEEN 1 AND 42949672940 AND length(Currency) = 3 AND (OpenRegistrationId IS NULL OR OpenRegistrationId = RegistrationId)");
                    table.ForeignKey(
                        name: "FK_PaymentAttempt_MerchantConfiguration_ConfigurationId",
                        column: x => x.ConfigurationId,
                        principalTable: "MerchantConfiguration",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAttempt_RegistrationFinance_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "RegistrationFinance",
                        principalColumn: "RegistrationId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentObligation",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    RegisteredTeamId = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false, collation: "utf8mb4_0900_bin"),
                    UnitPriceMinor = table.Column<int>(type: "int", nullable: false),
                    PricingModel = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentObligation", x => x.Id);
                    table.UniqueConstraint("AK_PaymentObligation_Id_RegistrationId", x => new { x.Id, x.RegistrationId });
                    table.CheckConstraint("CK_Obligation_Unit", "UnitPriceMinor > 0 AND length(Currency) = 3");
                    table.ForeignKey(
                        name: "FK_PaymentObligation_RegisteredTeams_RegisteredTeamId",
                        column: x => x.RegisteredTeamId,
                        principalTable: "RegisteredTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentObligation_RegistrationFinance_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "RegistrationFinance",
                        principalColumn: "RegistrationId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentEvent",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    AttemptId = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(48)", maxLength: 48, nullable: false, collation: "utf8mb4_0900_bin"),
                    EventKey = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: true, collation: "utf8mb4_0900_bin"),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentEvent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentEvent_PaymentAttempt_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "PaymentAttempt",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentOperation",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    AttemptId = table.Column<int>(type: "int", nullable: false),
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    RequestKey = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false, collation: "utf8mb4_0900_bin"),
                    Fingerprint = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    ProviderKey = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    Action = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: true),
                    ObligationId = table.Column<int>(type: "int", nullable: true),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CompletedUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentOperation", x => x.Id);
                    table.CheckConstraint("CK_Operation_Amount", "AmountMinor BETWEEN 1 AND 42949672940");
                    table.ForeignKey(
                        name: "FK_PaymentOperation_PaymentAttempt_AttemptId_RegistrationId",
                        columns: x => new { x.AttemptId, x.RegistrationId },
                        principalTable: "PaymentAttempt",
                        principalColumns: new[] { "Id", "RegistrationId" },
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ObligationChange",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ObligationId = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    DeltaMinor = table.Column<long>(type: "bigint", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObligationChange", x => x.Id);
                    table.CheckConstraint("CK_Change_Delta", "DeltaMinor <> 0 AND Quantity >= 0");
                    table.ForeignKey(
                        name: "FK_ObligationChange_PaymentObligation_ObligationId",
                        column: x => x.ObligationId,
                        principalTable: "PaymentObligation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentAllocation",
                columns: table => new
                {
                    AttemptId = table.Column<int>(type: "int", nullable: false),
                    ObligationId = table.Column<int>(type: "int", nullable: false),
                    RegistrationId = table.Column<int>(type: "int", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    HoldsPlace = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocation", x => new { x.AttemptId, x.ObligationId });
                    table.CheckConstraint("CK_Allocation_Amount", "AmountMinor BETWEEN 1 AND 2147483647");
                    table.ForeignKey(
                        name: "FK_PaymentAllocation_PaymentAttempt_AttemptId_RegistrationId",
                        columns: x => new { x.AttemptId, x.RegistrationId },
                        principalTable: "PaymentAttempt",
                        principalColumns: new[] { "Id", "RegistrationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocation_PaymentObligation_ObligationId_Registratio~",
                        columns: x => new { x.ObligationId, x.RegistrationId },
                        principalTable: "PaymentObligation",
                        principalColumns: new[] { "Id", "RegistrationId" },
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PaymentMovement",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    AttemptId = table.Column<int>(type: "int", nullable: false),
                    ObligationId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                    TransactionReference = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: false, collation: "utf8mb4_0900_bin"),
                    AtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentMovement", x => x.Id);
                    table.CheckConstraint("CK_Movement_Amount", "AmountMinor BETWEEN 1 AND 2147483647");
                    table.ForeignKey(
                        name: "FK_PaymentMovement_PaymentAllocation_AttemptId_ObligationId",
                        columns: x => new { x.AttemptId, x.ObligationId },
                        principalTable: "PaymentAllocation",
                        principalColumns: new[] { "AttemptId", "ObligationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentMovement_PaymentAttempt_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "PaymentAttempt",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantConfiguration_OrganizationId_Realm_Provider_Id",
                table: "MerchantConfiguration",
                columns: new[] { "OrganizationId", "Realm", "Provider", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ObligationChange_ObligationId_Version",
                table: "ObligationChange",
                columns: new[] { "ObligationId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocation_AttemptId_RegistrationId",
                table: "PaymentAllocation",
                columns: new[] { "AttemptId", "RegistrationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocation_ObligationId_RegistrationId",
                table: "PaymentAllocation",
                columns: new[] { "ObligationId", "RegistrationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_CheckoutToken",
                table: "PaymentAttempt",
                column: "CheckoutToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_ConfigurationId",
                table: "PaymentAttempt",
                column: "ConfigurationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_OpenRegistrationId",
                table: "PaymentAttempt",
                column: "OpenRegistrationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_ProviderReference",
                table: "PaymentAttempt",
                column: "ProviderReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempt_RegistrationId",
                table: "PaymentAttempt",
                column: "RegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentEvent_AttemptId",
                table: "PaymentEvent",
                column: "AttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentEvent_EventKey",
                table: "PaymentEvent",
                column: "EventKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentMovement_AttemptId_ObligationId",
                table: "PaymentMovement",
                columns: new[] { "AttemptId", "ObligationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentMovement_TransactionReference_ObligationId_Kind",
                table: "PaymentMovement",
                columns: new[] { "TransactionReference", "ObligationId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentObligation_RegisteredTeamId",
                table: "PaymentObligation",
                column: "RegisteredTeamId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentObligation_RegistrationId",
                table: "PaymentObligation",
                column: "RegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOperation_AttemptId_RegistrationId",
                table: "PaymentOperation",
                columns: new[] { "AttemptId", "RegistrationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOperation_CompletedUtc",
                table: "PaymentOperation",
                column: "CompletedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOperation_ProviderKey",
                table: "PaymentOperation",
                column: "ProviderKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOperation_RegistrationId_RequestKey",
                table: "PaymentOperation",
                columns: new[] { "RegistrationId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SimulatedResult_ProviderReference",
                table: "SimulatedResult",
                column: "ProviderReference");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ObligationChange");

            migrationBuilder.DropTable(
                name: "PaymentEvent");

            migrationBuilder.DropTable(
                name: "PaymentMovement");

            migrationBuilder.DropTable(
                name: "PaymentOperation");

            migrationBuilder.DropTable(
                name: "SimulatedResult");

            migrationBuilder.DropTable(
                name: "PaymentAllocation");

            migrationBuilder.DropTable(
                name: "PaymentAttempt");

            migrationBuilder.DropTable(
                name: "PaymentObligation");

            migrationBuilder.DropTable(
                name: "MerchantConfiguration");

            migrationBuilder.DropTable(
                name: "RegistrationFinance");
        }
    }
}
