"""Rehearse the combined registration migrations on the existing isolated restore verifier."""
import hashlib
import json
import re
import subprocess
from pathlib import Path

from bundle import digest, require
from recovery import run

KNOWN_BEFORE_MAIL = [
    "20261211222458_InitialMySql", "20261212025453_OrganizationFoundation",
    "20261212064836_CommercialFoundation", "20261212184734_OrganizerPlanning",
    "20261212204102_TournamentVenueMap", "20261213003352_IndependentTournamentContacts",
    "20261213021155_PublicTeamRegistration", "20261213031016_CategoryAllocation",
    "20261213034310_OrganizerRegistrationManagement",
    "20261215121836_FlexibleParticipation", "20261215133607_PlayingConditions",
    "20261217010747_ParticipantAccounts", "20261217052333_TeamDiscovery",
    "20261223152020_SharedPayments", "20261227153946_UnifiedCheckout",
]
PREFIX = KNOWN_BEFORE_MAIL + ["20261228074949_TransactionalMail", "20261228124200_ClubEnquiries",
                             "20261229093616_MatchDuties", "20261231184403_AccountManagement"]
BASELINE = PREFIX[-1]
MIGRATIONS = ["20270101000011_PersonalAppearance"]
MAIL_TABLES = {
    "Notification": set("Id EventKey Kind TemplateVersion OrganizationId TournamentId RegistrationId EntryId ContactId UserId Receipt Recipient Language ClientTag ProofDigest SealedProof CreatedUtc NextUtc ExpiresUtc State Attempts LastUtc AcceptedUtc Failure Lease LeaseUntilUtc Submitting Retried".split()),
    "DeliveryAttempt": set("Id NotificationId StartedUtc EndedUtc Outcome".split()),
    "PaymentReceipt": set("Reference RegistrationId FirstMovementId Snapshot".split()),
    "MailPreference": set("OrganizationId TournamentId Version Inherit Language Routes".split()),
    "JobLease": set("Job Owner UntilUtc FinishedUtc StartedUtc LastTrigger Failures".split()),
    "ReconciliationCheck": set("AttemptId Failures NextUtc".split()),
}
ENQUIRY_COLUMNS = {
    "Reference": "varchar(24)", "OrganizationId": "int", "RequestDigest": "varchar(64)",
    "ContentDigest": "varchar(64)", "Type": "varchar(12)", "Club": "varchar(120)",
    "Name": "varchar(120)", "Email": "varchar(200)", "Phone": "varchar(32)", "Area": "varchar(100)",
    "PreferredDate": "date", "Teams": "int", "Ages": "varchar(160)", "Format": "varchar(8)",
    "Message": "varchar(3000)", "Language": "varchar(2)", "CreatedUtc": "datetime(6)",
    "Status": "int", "Version": "int", "UpdatedById": "int", "UpdatedUtc": "datetime(6)",
}
NULLABLE = set("Club Phone Area PreferredDate Teams Ages Format Message UpdatedById UpdatedUtc".split())
MAIL_TABLES["Notification"].add("EnquiryReference")
ACCOUNT_COLUMNS = {"BannedUtc", "ClosedUtc", "SuspendedUntilUtc", "ManagementVersion"}
APPEARANCE_COLUMNS = {"AppearanceMode": 8, "ColourTheme": 16}
DUTY_TABLES = {
    "AccountActions": set("Id UserId ActorId Action Reason AtUtc UntilUtc".split()),
    "Duties": set("Id TournamentId Email UserId Digest ExpiresUtc RevokedUtc AcceptedUtc Version Entire Language".split()),
    "DutyPitch": set("MatchDutyId Code".split()),
    "DutyFixture": set("MatchDutyId MatchId TournamentId".split()),
    "SportingEntries": set("Id OrganizationId TournamentId MatchId ActorId DutyId DutyVersion Command Operation AtUtc Before After".split()),
}
FINANCE_TABLES = {
    "CheckoutRecovery": set("RegistrationId ContactDigest LinkDigest LinkExpiresUtc AccessDigest AccessExpiresUtc".split()),
    "RegistrationConfirmation": set("TournamentId AfterPayment Version".split()),
    "MerchantConfiguration": set("Id OrganizationId Realm Mode Onboarding Active Provider Merchant Methods Currencies CredentialReference SigningKeyReference Callback ReservationMinutes ActorId AtUtc".split()),
    "RegistrationFinance": set("RegistrationId Realm GuestDigest".split()),
    "SimulatedResult": set("ProviderKey ProviderReference Merchant Realm State AmountMinor Currency AtUtc".split()),
    "PaymentAttempt": set("Id RegistrationId OpenRegistrationId ConfigurationId ProviderReference CheckoutToken Revision Currency AmountMinor ExpiresUtc State ReviewReason".split()),
    "PaymentObligation": set("Id RegistrationId RegisteredTeamId Currency UnitPriceMinor PricingModel".split()),
    "PaymentEvent": set("Id AttemptId State Outcome EventKey AtUtc".split()),
    "PaymentOperation": set("Id AttemptId RegistrationId RequestKey Fingerprint ProviderKey Action ActorId ObligationId AmountMinor CreatedUtc CompletedUtc".split()),
    "ObligationChange": set("Id ObligationId Version Revision Quantity DeltaMinor AtUtc ActorId".split()),
    "PaymentAllocation": set("AttemptId ObligationId RegistrationId AmountMinor HoldsPlace".split()),
    "PaymentMovement": set("Id AttemptId ObligationId Kind AmountMinor TransactionReference AtUtc".split()),
}
HISTORY = PREFIX + MIGRATIONS
DATABASE = "ligacupfodbold_dk_db_staging"


def catalog(query):
    rows = query("SELECT TABLE_NAME,COLUMN_NAME FROM information_schema.COLUMNS "
                 "WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME,ORDINAL_POSITION")
    tables = {}
    for row in rows.splitlines():
        table, column = row.decode("ascii").split("\t")
        require(all(re.fullmatch(r"[a-zA-Z0-9_]+", v) for v in (table, column)), "Unexpected schema identifier")
        tables.setdefault(table, []).append(column)
    return tables


def inventory(query, tables):
    results = {}
    for table, columns in sorted(tables.items()):
        if table == "__EFMigrationsHistory":
            continue
        fields = ",".join("HEX(CAST(`" + c + "` AS BINARY))" for c in columns)
        rows = query(f"SELECT SHA2(JSON_ARRAY({fields}),256) FROM `{table}` ORDER BY 1")
        results[table] = {"count": len(rows.splitlines()), "sha256": hashlib.sha256(rows).hexdigest()}
    return results


def business_inventory(query, *, polling=False):
    tables = catalog(query)
    # Tester sign-ins issue and revoke sessions and update the sign-in timestamp.
    tables.pop("RefreshTokens")
    tables["Users"].remove("LastLoginUtc")
    # Only the between-run comparison tolerates the normal IIS pump's heartbeat.
    # Frozen inventories include every lease field and every sign-in/session value.
    if polling:
        for column in ("StartedUtc", "FinishedUtc", "Owner", "UntilUtc"):
            tables["JobLease"].remove(column)
    rows = inventory(query, tables)
    return {"tables": rows, "digest": hashlib.sha256(json.dumps(rows, sort_keys=True).encode()).hexdigest()}


def migration_history(query):
    return query("SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId").decode().splitlines()


def validate_plan(plan):
    require(plan["database"] == DATABASE and plan["applied"] == PREFIX and plan["pending"] == MIGRATIONS,
            "Unexpected staging database or migration range")


DUTY_INDEXES = """
AccountActions PK Id
AccountActions IX UserId,Id
Duties PK Id
Duties UQ Id,TournamentId
Duties UQ Digest
Duties UQ TournamentId,Email
Duties UQ UserId,TournamentId
DutyPitch PK MatchDutyId,Code
DutyFixture PK MatchDutyId,MatchId
DutyFixture IX MatchDutyId,TournamentId
DutyFixture IX MatchId,TournamentId
SportingEntries PK Id
SportingEntries IX OrganizationId,TournamentId,Id
"""
DUTY_KEYS = """
Duties TournamentId Tournaments Id CASCADE
Duties UserId Users Id RESTRICT
DutyFixture MatchDutyId,TournamentId Duties Id,TournamentId CASCADE
DutyFixture MatchId,TournamentId Matches Id,TournamentId CASCADE
DutyPitch MatchDutyId Duties Id CASCADE
"""


def check_duty_schema(query):
    names = ",".join(f"'{n}'" for n in sorted(DUTY_TABLES))
    indexes = query(f"""
        SELECT TABLE_NAME, IF(INDEX_NAME='PRIMARY','PK',IF(NON_UNIQUE,'IX','UQ')),
               GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)
        FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ({names}) AND IS_VISIBLE='YES' AND SUB_PART IS NULL
        GROUP BY TABLE_NAME,INDEX_NAME,NON_UNIQUE""")
    keys = query(f"""
        SELECT k.TABLE_NAME,GROUP_CONCAT(k.COLUMN_NAME ORDER BY k.ORDINAL_POSITION),
               k.REFERENCED_TABLE_NAME,GROUP_CONCAT(k.REFERENCED_COLUMN_NAME ORDER BY k.ORDINAL_POSITION),r.DELETE_RULE
        FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r
        USING (CONSTRAINT_SCHEMA,CONSTRAINT_NAME,TABLE_NAME)
        WHERE k.TABLE_SCHEMA=DATABASE() AND k.REFERENCED_TABLE_SCHEMA=DATABASE() AND k.TABLE_NAME IN ({names})
        GROUP BY k.TABLE_NAME,k.CONSTRAINT_NAME,k.REFERENCED_TABLE_NAME,r.DELETE_RULE""")
    for data, expected in ((indexes, DUTY_INDEXES), (keys, DUTY_KEYS)):
        require(sorted(data.decode("ascii").strip().replace("\t", " ").splitlines()) == sorted(expected.strip().splitlines()),
                "Unexpected match duty constraints")


def check_upgrade(query):
    require(migration_history(query) == HISTORY, "Unexpected upgraded migration history")
    require(query("SELECT COLUMN_TYPE,IS_NULLABLE,COLLATION_NAME FROM information_schema.COLUMNS "
                  "WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='Registrations' AND COLUMN_NAME='Language'").strip()
            == b"varchar(2)\tYES\tutf8mb4_0900_bin", "Wrong registration language definition")
    columns = query("SELECT COLUMN_NAME,COLUMN_TYPE,IS_NULLABLE,COALESCE(COLLATION_NAME,'-') "
                    "FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='Enquiries' "
                    "ORDER BY ORDINAL_POSITION").decode("ascii").splitlines()
    expected = ["\t".join((name, kind, "YES" if name in NULLABLE else "NO",
                           "utf8mb4_0900_bin" if kind.startswith("varchar") else "-"))
                for name, kind in ENQUIRY_COLUMNS.items()]
    require(columns == expected, "Unexpected enquiry column definitions")
    require(query("SELECT COLUMN_TYPE,IS_NULLABLE,COLLATION_NAME FROM information_schema.COLUMNS "
                  "WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='Notification' AND COLUMN_NAME='EnquiryReference'").strip()
            == b"varchar(24)\tYES\tutf8mb4_0900_bin", "Wrong notification enquiry reference")
    # Existing restrictions and audit rows are part of the frozen inventory.
    for column, size in APPEARANCE_COLUMNS.items():
        require(query("SELECT COLUMN_TYPE,IS_NULLABLE,COLLATION_NAME FROM information_schema.COLUMNS "
                      f"WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='Users' AND COLUMN_NAME='{column}'").strip()
                == f"varchar({size})\tYES\tutf8mb4_0900_bin".encode(), "Wrong appearance column definition")
    require(query("SELECT COUNT(*) FROM `Users` WHERE AppearanceMode IS NOT NULL OR ColourTheme IS NOT NULL").strip() == b"0",
            "Migration assigned an unexpected appearance")
    check_duty_schema(query)


# Ordered column lists include composite keys that bind financial records to one enrollment.
INDEXES = """
Enquiries PK Reference
Enquiries UQ OrganizationId,RequestDigest
Enquiries IX OrganizationId,ContentDigest,CreatedUtc
Enquiries IX OrganizationId,CreatedUtc
Enquiries IX OrganizationId,Status,CreatedUtc
Notification IX EnquiryReference
Notification PK Id
Notification UQ EventKey
Notification IX ExpiresUtc
Notification IX OrganizationId,CreatedUtc
Notification IX UserId,Kind
Notification IX State,NextUtc
DeliveryAttempt PK Id
DeliveryAttempt IX NotificationId
PaymentReceipt PK Reference
PaymentReceipt UQ FirstMovementId
PaymentReceipt IX RegistrationId
JobLease PK Job
MailPreference PK OrganizationId,TournamentId
ReconciliationCheck PK AttemptId
CheckoutRecovery PK RegistrationId
MerchantConfiguration IX OrganizationId,Realm,Provider,Id
MerchantConfiguration PK Id
ObligationChange PK Id
ObligationChange UQ ObligationId,Version
PaymentAllocation IX AttemptId,RegistrationId
PaymentAllocation IX ObligationId,RegistrationId
PaymentAllocation PK AttemptId,ObligationId
PaymentAttempt IX ConfigurationId
PaymentAttempt IX RegistrationId
PaymentAttempt PK Id
PaymentAttempt UQ CheckoutToken
PaymentAttempt UQ Id,RegistrationId
PaymentAttempt UQ OpenRegistrationId
PaymentAttempt UQ ProviderReference
PaymentEvent IX AttemptId
PaymentEvent PK Id
PaymentEvent UQ EventKey
PaymentMovement IX AttemptId,ObligationId
PaymentMovement PK Id
PaymentMovement UQ TransactionReference,ObligationId,Kind
PaymentObligation IX RegistrationId
PaymentObligation PK Id
PaymentObligation UQ Id,RegistrationId
PaymentObligation UQ RegisteredTeamId
PaymentOperation IX AttemptId,RegistrationId
PaymentOperation IX CompletedUtc
PaymentOperation PK Id
PaymentOperation UQ ProviderKey
PaymentOperation UQ RegistrationId,RequestKey
RegistrationConfirmation PK TournamentId
RegistrationFinance PK RegistrationId
SimulatedResult IX ProviderReference
SimulatedResult PK ProviderKey
"""
FOREIGN_KEYS = """
Enquiries OrganizationId Organizations Id
PaymentReceipt FirstMovementId PaymentMovement Id
PaymentReceipt RegistrationId Registrations Id
CheckoutRecovery RegistrationId RegistrationFinance RegistrationId
MerchantConfiguration OrganizationId Organizations Id
ObligationChange ObligationId PaymentObligation Id
PaymentAllocation AttemptId,RegistrationId PaymentAttempt Id,RegistrationId
PaymentAllocation ObligationId,RegistrationId PaymentObligation Id,RegistrationId
PaymentAttempt ConfigurationId MerchantConfiguration Id
PaymentAttempt RegistrationId RegistrationFinance RegistrationId
PaymentEvent AttemptId PaymentAttempt Id
PaymentMovement AttemptId PaymentAttempt Id
PaymentMovement AttemptId,ObligationId PaymentAllocation AttemptId,ObligationId
PaymentObligation RegisteredTeamId RegisteredTeams Id
PaymentObligation RegistrationId RegistrationFinance RegistrationId
PaymentOperation AttemptId,RegistrationId PaymentAttempt Id,RegistrationId
RegistrationConfirmation TournamentId Tournaments Id
RegistrationFinance RegistrationId Registrations Id
"""
CHECKS = """
MerchantConfiguration CK_Merchant_Minutes (ReservationMinutes between 1 and 1440)
ObligationChange CK_Change_Delta ((DeltaMinor <> 0) and (Quantity >= 0))
PaymentAllocation CK_Allocation_Amount (AmountMinor between 1 and 2147483647)
PaymentAttempt CK_Attempt_Amount ((AmountMinor between 1 and 42949672940) and (length(Currency) = 3) and ((OpenRegistrationId is null) or (OpenRegistrationId = RegistrationId)))
PaymentMovement CK_Movement_Amount (AmountMinor between 1 and 2147483647)
PaymentObligation CK_Obligation_Unit ((UnitPriceMinor > 0) and (length(Currency) = 3))
PaymentOperation CK_Operation_Amount (AmountMinor between 1 and 42949672940)
"""


def check_financial_schema(query):
    names = ",".join(f"'{n}'" for n in sorted({"Enquiries"} | MAIL_TABLES.keys() | FINANCE_TABLES.keys()))

    def rows(sql):
        return sorted(line.replace("`", "").replace("\t", " ") for line in query(sql).decode("ascii").splitlines())

    indexes = rows(f"""
        SELECT TABLE_NAME, IF(INDEX_NAME='PRIMARY','PK',IF(NON_UNIQUE,'IX','UQ')),
               GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)
        FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ({names}) AND IS_VISIBLE='YES' AND SUB_PART IS NULL
        GROUP BY TABLE_NAME,INDEX_NAME,NON_UNIQUE""")
    links = rows(f"""
        SELECT k.TABLE_NAME,GROUP_CONCAT(k.COLUMN_NAME ORDER BY k.ORDINAL_POSITION),
               k.REFERENCED_TABLE_NAME,GROUP_CONCAT(k.REFERENCED_COLUMN_NAME ORDER BY k.ORDINAL_POSITION)
        FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r
        USING (CONSTRAINT_SCHEMA,CONSTRAINT_NAME,TABLE_NAME)
        WHERE k.TABLE_SCHEMA=DATABASE() AND k.REFERENCED_TABLE_SCHEMA=DATABASE()
          AND k.TABLE_NAME IN ({names}) AND r.DELETE_RULE='RESTRICT'
        GROUP BY k.TABLE_NAME,k.CONSTRAINT_NAME,k.REFERENCED_TABLE_NAME""")
    checks = rows(f"""
        SELECT t.TABLE_NAME,t.CONSTRAINT_NAME,c.CHECK_CLAUSE
        FROM information_schema.TABLE_CONSTRAINTS t JOIN information_schema.CHECK_CONSTRAINTS c
        USING (CONSTRAINT_SCHEMA,CONSTRAINT_NAME)
        WHERE t.TABLE_SCHEMA=DATABASE() AND t.TABLE_NAME IN ({names}) AND t.ENFORCED='YES'""")
    cascade = rows("""
        SELECT k.TABLE_NAME,k.COLUMN_NAME,k.REFERENCED_TABLE_NAME,k.REFERENCED_COLUMN_NAME
        FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r
        USING (CONSTRAINT_SCHEMA,CONSTRAINT_NAME,TABLE_NAME)
        WHERE k.TABLE_SCHEMA=DATABASE() AND k.REFERENCED_TABLE_SCHEMA=DATABASE()
          AND k.TABLE_NAME='DeliveryAttempt' AND r.DELETE_RULE='CASCADE'""")
    require(cascade == ["DeliveryAttempt NotificationId Notification Id"], "Missing attempt cleanup constraint")
    require(indexes == sorted(INDEXES.strip().splitlines()), "Unexpected payment indexes")
    require(links == sorted(FOREIGN_KEYS.strip().splitlines()), "Unexpected payment foreign keys or delete rules")
    require(checks == sorted(CHECKS.strip().splitlines()), "Unexpected payment check constraints")
    return {"indexes": len(indexes), "restrictForeignKeys": len(links), "enforcedChecks": len(checks)}


def verify_live(cnf, proof, upgraded):
    from registration_fixture_cleanup import mysql_session
    with mysql_session(cnf) as query:
        query("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY")
        if upgraded:
            check_upgrade(query)
            require(check_financial_schema(query) == proof["financialSchema"], "Live financial schema mismatch")
        else:
            require(migration_history(query) == PREFIX, "Source migration history changed")
        require(inventory(query, catalog(query)) == proof["upgradedTables" if upgraded else "preservedTables"],
                "Live data differs from isolated restore")


def rehearse(name, base, env, database, folder, executable):
    require(database == DATABASE and name.startswith("ligacup-restore-"), "Unexpected rehearsal target")
    network = subprocess.check_output(["docker", "inspect", "-f", "{{.HostConfig.NetworkMode}}", name]).strip()
    require(network == b"none", "Rehearsal requires a network-isolated MySQL container")

    def query(statement):
        return run(base + ["mysql", "--protocol=socket", "-uroot", "-BN", database, "-e", statement],
                   env=env, stdout=subprocess.PIPE).stdout

    before = migration_history(query)
    require(before == PREFIX, "Unexpected pre-registration migration history")
    tables = catalog(query)
    preserved = inventory(query, tables)
    executable = Path(executable).resolve(strict=True)
    run(["docker", "cp", str(executable), name + ":/tmp/ligacup-migrate"], stdout=subprocess.DEVNULL)
    run(["docker", "exec", name, "chmod", "700", "/tmp/ligacup-migrate"], stdout=subprocess.DEVNULL)
    # This password is generated for the disposable server and never refers to a hosted account.
    connection = f"Server=127.0.0.1;Port=3306;Database={database};User ID=root;Password={env['MYSQL_PWD']};SslMode=Required"
    run(["docker", "exec", "-e", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1",
         "-e", "DOTNET_SYSTEM_GLOBALIZATION_PREDEFINED_CULTURES_ONLY=0",
         "-e", "DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp/ligacup-bundle", name,
         "/tmp/ligacup-migrate", MIGRATIONS[-1], "--connection", connection], stdout=subprocess.DEVNULL)
    check_upgrade(query)
    upgraded = catalog(query)
    expected = {name: set(columns) for name, columns in tables.items()}
    require(ACCOUNT_COLUMNS <= expected["Users"] and not expected["Users"].intersection(APPEARANCE_COLUMNS),
            "Unexpected account management baseline")
    require(all(expected.get(k) == v for k, v in DUTY_TABLES.items()), "Unexpected baseline duty schema")
    expected["Users"].update(APPEARANCE_COLUMNS)
    require(all(expected.get(k) == v for k, v in FINANCE_TABLES.items()), "Unexpected baseline payment schema")
    require(all(expected.get(k) == v for k, v in MAIL_TABLES.items()), "Unexpected baseline mail schema")
    require("Language" in expected["Registrations"], "Missing registration language baseline")
    require(expected.get("Enquiries") == set(ENQUIRY_COLUMNS), "Unexpected baseline enquiry schema")
    require({name: set(columns) for name, columns in upgraded.items()} == expected, "Unexpected column inventory")
    require(inventory(query, tables) == preserved, "A pre-existing row changed in the migration rehearsal")
    proof = {"network": "none", "from": BASELINE, "prefix": before, "applied": MIGRATIONS,
             "bundleSha256": digest(executable), "preservedTables": preserved,
             "financialSchema": check_financial_schema(query),
             "upgradedTables": inventory(query, upgraded), "afterMigration": business_inventory(query, polling=True)}
    (folder / "registration-rehearsal.json").write_text(json.dumps(proof, indent=2))
    print(f"Registration migration rehearsal preserved {len(preserved)} table inventories.", flush=True)
