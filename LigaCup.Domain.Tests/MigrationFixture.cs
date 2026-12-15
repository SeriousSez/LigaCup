using System.Security.Cryptography;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using LigaCup.Migration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;

namespace LigaCup.Domain.Tests;

internal class LocalMigrationFactAttribute : FactAttribute
{
    public LocalMigrationFactAttribute()
    {
        if (!LocalMySqlDatabase.Enabled) Skip = "Requires the isolated local MySQL integration server.";
    }
}

internal sealed class MigrationHost(string provider, string connection, string key) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", provider);
        builder.UseSetting("ConnectionStrings:LigaCup" + provider, connection);
        builder.UseSetting("Jwt:Key", key);
        builder.UseSetting("Bootstrap:OwnerUserId", "17");
        builder.UseSetting("Bootstrap:PlatformAdminUserId", "17");
        builder.UseSetting("Admin:Username", MigrationFixture.Username);
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }
}

internal sealed class MigrationFixture : IDisposable
{
    public const string Username = "prøveleder";
    public readonly string Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public readonly string Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    public readonly string Root = Directory.CreateTempSubdirectory("ligacup-rehearsal-").FullName;
    public string Backup => Path.Combine(Root, "snapshot.db");
    public string Uploads => Path.Combine(Root, "uploads");
    public string Destination => Path.Combine(Root, "restored-uploads");
    public AuthResponse PriorSession { get; private set; } = null!;
    public string PriorReply { get; private set; } = "";
    public static string Sqlite(string path) => new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
    public static string DbName(LocalMySqlDatabase target) => new MySqlConnectionStringBuilder(target.ConnectionString).Database;
    public ImportOptions Options(LocalMySqlDatabase target, ImportMode mode) => new(mode, Backup, DbName(target), Uploads,
        Destination, new Uri("https://old.example.test"), new Uri("https://new.example.test"));

    public static void BackupTo(string source, string destination)
    {
        using var input = new SqliteConnection(Sqlite(source));
        using var output = new SqliteConnection(Sqlite(destination));
        input.Open();
        output.Open();
        input.BackupDatabase(output);
        using var settings = output.CreateCommand();
        settings.CommandText = "PRAGMA journal_mode=DELETE";
        settings.ExecuteScalar();
    }

    public async Task Seed()
    {
        var live = Path.Combine(Root, "original.db");
        Directory.CreateDirectory(Path.Combine(Uploads, "2024"));
        await File.WriteAllBytesAsync(Path.Combine(Uploads, "2024", "kort.png"), [137, 80, 78, 71, 13, 10, 26, 10]);
        await File.WriteAllTextAsync(Path.Combine(Uploads, "unused.png"), "orphan");
        await using (var db = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite(Sqlite(live)).Options))
        {
            await db.Database.MigrateAsync();
            db.Users.Add(new User { Id = 17, Username = Username, PasswordHash = PasswordHasher.Hash(Password) });
            var date = new DateTime(2024, 6, 8, 10, 3, 0, DateTimeKind.Utc).AddTicks(1234567);
            foreach (var (n, format) in new[] { TournamentFormat.League, TournamentFormat.GroupsThenKnockout, TournamentFormat.KnockoutOnly }.Index())
            {
                var id = (n + 1) * 100;
                var group = format == TournamentFormat.GroupsThenKnockout ? id : (int?)null;
                db.Tournaments.Add(new Tournament { OrganizationId = 1, Id = id, Slug = "cup-" + id, Name = "Øresund ⚽ " + id, Format = format,
                    Season = 2024, TrackPlayers = true, ShowMatchTimesOnly = false, TournamentDateUtc = date, Status = TournamentStatus.InProgress,
                    Rules = "<p>Regler <img src='https://old.example.test/uploads/rules/2024/kort.png'></p>",
                    Parking = "<img src='/uploads/rules/2024/kort.png'><a href='https://external.example.test/uploads/rules/x'>P</a>" });
                db.Listings.Add(new CommercialListing { TournamentId = id, ResultsOnly = true, Publication = PublicationState.Published });
                if (group.HasValue) db.Groups.Add(new TournamentGroup { Id = id, TournamentId = id, Name = "Pulje Å", SortOrder = 2 });
                db.Teams.AddRange(new Team { Id = id, TournamentId = id, GroupId = group, Name = "Rød", PointsAdjustment = -1 },
                    new Team { Id = id+1, TournamentId = id, GroupId = group, Name = "Blå", SortOrder = 4 });
                db.Players.Add(new Player { Id = id, TeamId = id, Name = "Søren", ShirtNumber = 9 });
                db.Matches.Add(new Match { Id = id, TournamentId = id, GroupId = group, Round = 2, SortOrder = 5,
                    Stage = format == TournamentFormat.KnockoutOnly ? MatchStage.SemiFinal : MatchStage.Group,
                    HomeTeamId = id, AwayTeamId = id+1, HomeScore = 2, AwayScore = 2,
                    Status = n == 0 ? MatchStatus.Live : MatchStatus.Finished, KickoffUtc = date,
                    HomePenalties = n == 2 ? 5 : null, AwayPenalties = n == 2 ? 4 : null,
                    ClockStartedUtc = n == 0 ? DateTime.UtcNow.AddSeconds(-120) : null, PeriodElapsedSeconds = 12 });
                if (n != 0) db.Matches.Add(new Match { Id = id+1, TournamentId = id, Stage = MatchStage.Final,
                    HomeTeamId = n == 2 ? id : null, AwayPlaceholder = "Vinder SF2", Round = 3 });
                db.MatchEvents.Add(new MatchEvent { TournamentId = id, Id = id, MatchId = id, TeamId = id, PlayerId = id, Minute = 6, Type = MatchEventType.Goal });
            }
            await db.SaveChangesAsync();
            var commercial = db.Listings.Local.First(l => l.TournamentId == 100);
            commercial.Offerings.Add(new ParticipationOffering { Name = "U9", CompetitionId = 100, Currency = "DKK", PricingModel = PricingModel.PerTeam, FeeMinor = 32000, Capacity = 8 });
            var contact = new OrganizationContact { OrganizationId = 1, Email = "review@example.test", TournamentEligible = true, TournamentDefault = true, Verified = true, Purpose = ContactPurpose.Tournament };
            db.Contacts.Add(contact);
            await db.SaveChangesAsync();
            commercial.Contacts.Add(new ListingContact { ContactId = contact.Id });
            foreach (var cup in db.Tournaments.Local) cup.FirstHomeTeamId = cup.Id;
            await db.SaveChangesAsync();
        }
        using (var app = new MigrationHost("Sqlite", Sqlite(live), Key))
        using (var client = app.CreateClient())
        {
            PriorSession = await Phase1ApiFactory.Login(client, Username, Password);
            client.DefaultRequestHeaders.Add("Idempotency-Key", "cup-op");
            using var reply = await client.PostAsync("/api/live/matches/100/score/home/1", null);
            reply.EnsureSuccessStatusCode();
            PriorReply = await reply.Content.ReadAsStringAsync();
        }
        BackupTo(live, Backup);
    }

    public Task<ImportReport> Run(LocalMySqlDatabase target, ImportMode mode) =>
        TournamentImport.RunAsync(Options(target, mode), target.ConnectionString);
    public static void Success(ImportReport result) =>
        Assert.True(result.ExitCode == 0, result.Stage + " " + string.Join(", ", result.Findings));
    public void Dispose() => Directory.Delete(Root, true);
}
