# Liga Cup

A live tournament site for the Liga Cup. The organiser updates scores from a phone during matches, and every group table, knockout bracket and top scorer list on the public site updates itself instantly.

- Backend: ASP.NET Core 10 minimal APIs, EF Core, SignalR
- Frontend: Angular 21 standalone components with signals
- Persistence uses SQLite or MySQL 8.4 with independent EF Core migrations.
- [Shared payments and local checkout review](docs/reviews/LIGA6A-shared-payments.md) covers owner-enabled simulation, recovery and the future merchant activation checklist. Production payments remain disabled.
- [Direct Vipps MobilePay review](docs/reviews/LIGA6B2-vipps.md) covers local Danish test payments, the secure opt-in rehearsal and external acceptance still required.
- [Stripe sandbox setup and review](docs/reviews/LIGA6B1-stripe.md) includes one-command local setup and the accepted Stripe-hosted test payments, refunds, signed callbacks and reconciliation. Staging retains the simulator and production payments remain disabled.

## How it is put together

| Project                      | What lives there                                                                                                            |
| ---------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| `LigaCup.Domain`             | Entities, plus the standings calculator and fixture generator. Pure logic with no dependencies, so it is fully unit tested. |
| `LigaCup.Infrastructure`     | EF Core context, migrations and the database provider configuration.                                                        |
| `LigaCup.ApplicationService` | Services, DTOs, JWT auth and password hashing.                                                                              |
| `LigaCup.API`                | Minimal API endpoints and the SignalR hub.                                                                                  |
| `LigaCup.Migration`          | Legacy SQLite import utility. Historical reference only, outside release acceptance. |
| `LigaCup.Domain.Tests`       | xUnit tests for the football rules.                                                                                         |
| `ligacup-web`                | The Angular client.                                                                                                         |

## Running it locally

Use the .NET 10 SDK selected by `global.json` (10.0.405 or a later servicing patch in that feature band). The release checks require .NET and ASP.NET Core runtime packs at 10.0.16 or later in the 10.0 line.

From the repository root in PowerShell 7, provision your local developer account once. The prompt keeps the password out of command history. The generated signing key lets local sessions survive an API restart.

```powershell
$localAdmin = Get-Credential -Message 'Choose your LigaCup development username and password'
@{
    Admin = @{
        Username = $localAdmin.UserName
        Email = Read-Host 'Development admin email'
        Password = $localAdmin.GetNetworkCredential().Password
    }
    Bootstrap = @{
        OwnerUserId = Read-Host 'Designated active organization owner ID (1 for your first account on a fresh database)'
        PlatformAdminUserId = Read-Host 'Designated active platform administrator ID (1 for that same fresh account)'
    }
    Jwt = @{ Key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48)) }
} | ConvertTo-Json | dotnet user-secrets set --project LigaCup.API
Remove-Variable localAdmin
dotnet run --project LigaCup.API
```

The development profile listens on port 5099 and uses SQLite at `App_Data/ligacup.dev.db` under the API working directory. The configured database path is authoritative. For an older installation that used a hosting fallback directory, set `ConnectionStrings__LigaCupSqlite` to the absolute path of the existing file. The API provisions the first account on an empty database from `Admin` configuration. Ownership and platform administration require explicit designation.

## Organizations and bootstrap

For an upgrade, identify the two designated active account IDs in a trusted, read-only copy of `Users` before starting the API. Confirm the business owner's identity separately. Set `Bootstrap__OwnerUserId` and `Bootstrap__PlatformAdminUserId` in the local environment or use the corresponding user secrets above. The same person may hold both roles. Invalid or missing required IDs stop startup and roll back the bootstrap transaction. Remove the bootstrap settings after assignment. Subsequent startups preserve assigned roles.

The migration assigns historical tournaments and memberships to LigaCup Fodbold. Legacy viewers, editors and administrators become organization viewers, tournament managers and organization administrators respectively. The platform account role `Admin` is reserved for explicitly authorized platform account management. Organization access comes from active membership. In administration, choose an organization if prompted. Owners can change settings and assign another owner before relinquishing their own membership. Organization administrators can manage viewers and tournament managers. Platform administrators can manage organizations and staff accounts from the users page.

Public tournament URLs retain their global slugs. Hosted upgrades preserve the existing MySQL database and use native MySQL recovery points. The review includes the exact staging settings and local evidence. [LIGA3D organization foundation](docs/reviews/LIGA3D-organization-foundation.md)

## Language

The site is in Danish by default. A DA/EN button in the header switches language instantly and the choice is remembered in local storage. Translations live in [ligacup-web/src/app/core/i18n/strings.ts](ligacup-web/src/app/core/i18n/strings.ts), where the `Strings` interface forces both languages to stay in step: miss a key in one and the build fails.

Start the frontend in a second terminal:

```powershell
cd ligacup-web
npm start
```

Then open `http://localhost:4200`.

To test from a phone on the same network, open `http://<computer-ip>:4200`, using the
computer's LAN IPv4 address. The development client sends API requests back to that address on
port `5099`. Allow inbound TCP ports `4200` and `5099` through Windows Firewall if the phone cannot
connect.

Run the tests:

```powershell
dotnet test LigaCup.Domain.Tests
```

There is also an end to end check that drives the real API through a full tournament. Start the API first, then:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\smoke-test.ps1
```

## Tournament rules

Everything about the format is configurable per tournament from the setup screen.

- **Format**: group stage only, groups followed by a knockout bracket, or straight knockout.
- **Points**: the values for a win, a draw and a loss are all editable, so three points for a win is a default rather than a rule.
- **Group rounds**: play each pairing once, twice or more. Home advantage flips on every return leg.
- **Fixture times**: public match fixtures default to showing kickoff times only when a round is on one day. Choose whether to show times only; dates remain visible for any round whose matches span multiple days.
- **Tiebreakers**: an ordered list applied after points. Goal difference, goals scored, fewest conceded, most wins, head to head points, head to head goal difference, head to head goals scored, fewest disciplinary points and alphabetical. Head to head rules are worked out as a mini league between only the teams that are still level, which is how the real competitions do it.
- **Points adjustments**: an organiser can deduct or award points to a team, for example after a forfeit.
- **Players**: optional. Leave player tracking switched off and the app runs as a lightweight teams and scores tool. Switch it on and you get squads, a goalscorer feed and a top scorer table.
- **Rules images**: insert an image from an HTTPS URL, paste one from the clipboard, or upload a PNG, JPEG, GIF or WebP image up to 5 MB. Select an inserted image to choose a small, medium, large or full-width responsive size. Uploaded and pasted images are stored under the API's `wwwroot/uploads/rules` directory.
- **Parking**: new tournaments start with the default directions and parking map image. Maintain parking directions, maps and images in a dedicated setup tab that is also available to visitors on the tournament page; saved content is loaded unchanged when editing.

Group fixtures are generated with the circle method, so every team plays every other team and an odd number of teams gives each team exactly one bye by default. For league fixtures, organisers can enter the minimum number of teams sitting out per round when generating the schedule. If that leaves an odd number playing, one additional team sits out so matches remain paired; a final partial round may also have more teams sitting out. The knockout bracket is created up front with placeholders such as `Winner QF1`, and those resolve into real teams the moment a tie finishes. Level knockout ties are decided on the penalty shootout score.

## The match clock

The clock starts when the organiser presses **Live**, and it counts play time rather than wall-clock time. Half time and any mid-period timeout stop it, so a fifteen minute interval does not silently add fifteen minutes to the game. Coming back from the interval starts the next period, and the displayed minute continues from where that period begins, so a second half opens at 45' in a standard game.

Everything about it is configurable per tournament:

- **Periods and length**: two halves of 45 minutes by default. Set one period for a straight run, or four for quarters, and give each period whatever length suits the pitch.
- **Break length**: recorded for reference between periods.
- **Added time**: when enabled, play past the end of a period shows as `45+2`. Switch it off and the clock simply stops at the whistle. The organiser can also record the minutes the referee signalled.
- **Timeouts**: off by default. Turn it on and the live console gains a button that stops the clock inside a period for an injury or a break, then resumes the same period.
- **No clock at all**: switch the clock off entirely and the app becomes a plain scores-and-tables tool.

The server stores banked play time plus the moment the clock last started, rather than a rendered minute. Clients recompute from that once a second, so the minute keeps moving between live updates instead of freezing until the next goal. Every viewer therefore sees the same minute without the server having to broadcast a tick.

## Live updates

The API owns every calculation. When a score changes, the server recomputes the tables, bracket and scorer list and pushes the whole lot down the SignalR hub at `/hubs/live`. Clients join a group per tournament, so a busy match only sends data to the people actually watching it. The frontend patches its cached state from that message, meaning no polling and no recalculation in the browser.

The match clock is derived from the stored kickoff timestamp rather than counted in the browser, so every viewer sees the same minute.

## Local MySQL 8.4

Run these commands from the repository root in PowerShell 7 with Docker Compose. The development server uses a named volume on loopback port 33384. The integration server uses temporary storage on loopback port 33385. To change either binding, set `LIGACUP_MYSQL_DEV_PORT` or `LIGACUP_MYSQL_TEST_PORT` in the shell and use the same port for the API or test client.

Generate local credentials on first use. Keep the ignored file for subsequent starts of the development volume.

```powershell
if (!(Test-Path .env.ligacup-mysql)) {
    'ROOT','DEV','TEST' | ForEach-Object {
        "LIGACUP_MYSQL_${_}_PASSWORD=" + [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    } | Set-Content .env.ligacup-mysql
}
$localDb = Get-Content -Raw .env.ligacup-mysql | ConvertFrom-StringData
docker compose --env-file .env.ligacup-mysql -f compose.mysql.yml up -d development integration
docker compose --env-file .env.ligacup-mysql -f compose.mysql.yml --profile dev --profile test ps
```

Once both services report healthy, start the API with the development administrator password configured above.

```powershell
$devPort = $env:LIGACUP_MYSQL_DEV_PORT ?? '33384'
$env:Database__Provider = 'MySql'
$env:Database__ExpectedName = 'ligacup_dev'
$env:ConnectionStrings__LigaCupMySql = "Server=127.0.0.1;Port=$devPort;Database=ligacup_dev;User ID=ligacup_dev;Password=$($localDb.LIGACUP_MYSQL_DEV_PASSWORD);SslMode=Required"
dotnet run --project LigaCup.API
```

Open another PowerShell window at the repository root to run the regression suites. The MySQL test fixture always targets loopback, uses its own test account, and creates a fresh schema for each API host.

```powershell
dotnet test LigaCup.Domain.Tests -c Release --filter "LegacyImport!=true"
$localDb = Get-Content -Raw .env.ligacup-mysql | ConvertFrom-StringData
$env:LIGACUP_MYSQL_TEST_PASSWORD = $localDb.LIGACUP_MYSQL_TEST_PASSWORD
$env:LIGACUP_TEST_MYSQL = '1'
try {
    $env:LIGACUP_TEST_CONTAINER = docker compose --env-file .env.ligacup-mysql -f compose.mysql.yml --profile test ps -q integration
    if (!$env:LIGACUP_TEST_CONTAINER) { throw 'Start the isolated integration container first' }
    dotnet test LigaCup.Domain.Tests -c Release --filter "Category=DatabaseIntegration&Provider!=SQLite&LegacyImport!=true" -- xUnit.ParallelizeTestCollections=false
    if ($LASTEXITCODE) { throw 'Provider regressions failed' }
    dotnet test LigaCup.Domain.Tests -c Release --filter "Category=Migration&LegacyImport!=true" -- xUnit.ParallelizeTestCollections=false
    if ($LASTEXITCODE) { throw 'Native recovery regressions failed' }
} finally {
    Remove-Item Env:LIGACUP_TEST_MYSQL,Env:LIGACUP_MYSQL_TEST_PASSWORD,Env:LIGACUP_TEST_CONTAINER
}
```

Stop the API with Ctrl+C. The following command removes the two containers, discards the temporary test schemas and preserves the development volume. Closing the API shell clears its environment overrides.

```powershell
docker compose --env-file .env.ligacup-mysql -f compose.mysql.yml --profile dev --profile test down
```

## Legacy SQLite importer

Historical reference only. Compatibility with current schemas is unmaintained. Keep original databases and backups intact. The optional procedures below apply only to disposable copies. Twelve tests tagged `LegacyImport=true` cover the retired path. Keep SQLite development and regression tests, MySQL migrations, native dump and restore, readiness, authorization and isolation in every release. [Current staging and recovery procedure](docs/reviews/LIGA5-R2-INT.md).

Freeze application writes and uploads together. Take a consistent SQLite online backup and a matching copy of the API's `wwwroot/uploads/rules` tree. Use an empty, dedicated local MySQL 8.4 database and a separate destination upload directory. Keep the API stopped until verification finishes. The migration utility runs independently of the API.

Build once, then run each mode from the repository root. Supply your local migration account's connection string through the masked prompt in PowerShell 7. Substitute your backup paths and your legacy and destination API base URLs. Omit the new base URL to preserve owned absolute URLs.

```powershell
dotnet build LigaCup.Migration -c Release
$tool = 'LigaCup.Migration/bin/Release/net10.0/LigaCup.Migration.dll'
$env:LIGACUP_IMPORT_MYSQL = Read-Host 'Local MySQL connection string' -MaskInput
$inputs = @('--source', 'C:/rehearsal/backup.db', '--database', 'ligacup_it_rehearsal',
            '--media-source', 'C:/rehearsal/backup-uploads', '--media-target', 'C:/rehearsal/new-uploads',
            '--old-base-url', 'https://old.example.test', '--new-base-url', 'https://new.example.test')
dotnet $tool dry-run @inputs > C:/rehearsal/dry-run.json
if ($LASTEXITCODE -ne 0) { throw 'Review dry-run.json' }
```

After reviewing the plan, run the import and verification against the same inputs.

```powershell
try {
    dotnet $tool import @inputs > C:/rehearsal/import.json
    if ($LASTEXITCODE -ne 0) { throw 'Review import.json' }
    dotnet $tool verify @inputs > C:/rehearsal/verify.json
    if ($LASTEXITCODE -ne 0) { throw 'Review verify.json' }
} finally { Remove-Item Env:LIGACUP_IMPORT_MYSQL }
```

Dry-run inventories data and assets. Review its warnings and orphan list before running the import against a valuable backup. Existing application rows block import. Verification compares the target with the frozen source, so run it before sign-in or new scoring. Migrated users sign in with their existing passwords. The report includes backup and restore instructions, exit codes, test commands, security findings and LIGA3C configuration. [Migration and security report](docs/reviews/LIGA3B-migration-and-security.md)

## Simply.com deployment

The [managed staging runbook](docs/deployment.md) describes change-aware releases. The protected release workflow calls CI on pushes, compares each installed component with the candidate and packages the selected applications. Manual dispatch defaults to **prepare**. Production is disabled. Its protected-main and recorded environment approval requirements remain in place.

The owner must retire the remote legacy workflow before enabling releases, confirm the application roots and IIS architecture, configure separate authentication and recovery settings, and verify environment protection. The runbook covers these steps, the rollback boundary after writes reopen, and local validation commands. [LIGA3C deployment foundation](docs/reviews/LIGA3C-deployment-foundation.md)
