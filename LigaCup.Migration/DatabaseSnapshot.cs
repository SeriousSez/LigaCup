using System.Data.Common;
using System.Globalization;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace LigaCup.Migration;

internal sealed class TableData(IEntityType entity)
{
    internal string Name { get; } = entity.GetTableName()!;
    internal Type Type => entity.ClrType;
    internal IProperty[] Columns { get; } = entity.GetProperties().ToArray();
    internal Dictionary<object, object> Rows { get; } = [];
    internal object Copy(object row)
    {
        var clone = Activator.CreateInstance(Type)!;
        CopyTo(row, clone);
        return clone;
    }
    internal void CopyTo(object source, object destination)
    {
        foreach (var column in Columns)
            column.PropertyInfo!.SetValue(destination, column.PropertyInfo.GetValue(source));
    }
}

internal sealed class DatabaseSnapshot
{
    internal static readonly Type[] ImportOrder = [typeof(Organization), typeof(OrganizationVenue), typeof(VenueVersion), typeof(User), typeof(OrganizationMembership), typeof(Tournament), typeof(TournamentGroup),
        typeof(Team), typeof(Player), typeof(Match), typeof(MatchEvent), typeof(CommercialListing), typeof(ParticipationOffering), typeof(OrganizationContact), typeof(ListingContact), typeof(TeamRegistration), typeof(RegisteredTeam), typeof(AllocationChange), typeof(CommandReceipt), typeof(RefreshToken)];
    internal List<TableData> Tables { get; } = [];
    internal TableData Table<T>() => Tables.Single(t => t.Type == typeof(T));
    internal IEnumerable<T> Rows<T>() => Table<T>().Rows.Values.Cast<T>();

    internal static async Task<DatabaseSnapshot> ReadAsync(LigaCupContext db, MySqlLigaCupContext model, ImportReport report, bool source)
    {
        var snapshot = new DatabaseSnapshot();
        foreach (var type in ImportOrder)
        {
            var table = new TableData(model.Model.FindEntityType(type)!);
            snapshot.Tables.Add(table);
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = $"SELECT * FROM `{table.Name}` ORDER BY Id";
            using var reader = await command.ExecuteReaderAsync();
            var fields = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToHashSet(StringComparer.Ordinal);
            if (!fields.SetEquals(table.Columns.Select(c => c.Name)))
            {
                report.Block("unexpected-columns", table.Name);
                continue;
            }

            while (await reader.ReadAsync())
            {
                var row = Activator.CreateInstance(type)!;
                var valid = true;
                foreach (var column in table.Columns)
                {
                    var location = table.Name + "." + column.Name;
                    try
                    {
                        var value = Parse(reader[column.Name], column, source, report);
                        if (value is string text && column.GetMaxLength() is int limit && text.EnumerateRunes().Count() > limit)
                            report.Block("string-too-long", location);
                        column.PropertyInfo!.SetValue(row, value);
                    }
                    catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
                    {
                        report.Block("invalid-value-or-date", location);
                        valid = false;
                    }
                }
                if (!valid) continue;
                var id = type.GetProperty("Id")!.GetValue(row)!;
                if (id is int number && number <= 0) report.Block("nonpositive-id", table.Name);
                if (id is int.MaxValue && type != typeof(RefreshToken)) report.Block("exhausted-identifiers", table.Name);
                if (!table.Rows.TryAdd(id, row)) report.Block("duplicate-id", table.Name);
            }
        }
        return snapshot;
    }

    private static object? Parse(object raw, IProperty column, bool source, ImportReport report)
    {
        if (raw is DBNull) return column.IsNullable ? null : throw new FormatException();
        var type = Nullable.GetUnderlyingType(column.ClrType) ?? column.ClrType;
        if (type == typeof(string)) return raw is string text ? text : throw new FormatException();
        if (type == typeof(DateTime))
        {
            // EF SQLite writes a UTC wall-clock value. Reject offsets and ambiguous locale formats.
            DateTime date = raw switch
            {
                DateTime value => value,
                string s when DateTime.TryParseExact(s, ["yyyy-MM-dd HH:mm:ss.FFFFFFF","yyyy-MM-ddTHH:mm:ss.FFFFFFF","yyyy-MM-ddTHH:mm:ss.FFFFFFF'Z'"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) => value,
                _ => throw new FormatException()
            };
            if (date.Year < 1000) throw new FormatException();
            if (source && date.Ticks % 10 != 0) report.NormalizedTimestamps++;
            return new DateTime(date.Ticks - date.Ticks % 10, DateTimeKind.Utc);
        }
        if (raw is not (int or long or short or byte or sbyte or uint or ulong or bool)) throw new FormatException();
        if (type == typeof(long)) return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
        var number = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
        if (type == typeof(bool)) return number switch { 0 => false, 1 => true, _ => throw new FormatException() };
        if (type.IsEnum) return Enum.IsDefined(type, number) ? Enum.ToObject(type, number) : throw new FormatException();
        return type == typeof(int) ? number : throw new InvalidCastException();
    }

    internal void ValidateRelationships(ImportReport report)
    {
        var tournaments = Rows<Tournament>().ToDictionary(t => t.Id);
        var venues = Rows<OrganizationVenue>().ToDictionary(v => v.Id);
        var versions = Rows<VenueVersion>().ToDictionary(v => v.Id);
        foreach (var listing in Rows<CommercialListing>().Where(l => l.VenueVersionId.HasValue))
            if (!versions.TryGetValue(listing.VenueVersionId!.Value, out var version)
                || !venues.TryGetValue(version.VenueId, out var venue)
                || !tournaments.TryGetValue(listing.TournamentId, out var cup) || venue.OrganizationId != cup.OrganizationId)
                report.Block("foreign-venue", $"Listings/{listing.Id}");
        var listings = Rows<CommercialListing>().ToDictionary(l => l.Id);
        var registrations = Rows<TeamRegistration>().ToDictionary(r => r.Id);
        var offerings = Rows<ParticipationOffering>().ToDictionary(o => o.Id);
        foreach (var r in registrations.Values)
            if (!tournaments.TryGetValue(r.TournamentId, out var tournament) || r.OrganizationId != tournament.OrganizationId)
                report.Block("foreign-registration", $"Registrations/{r.Id}");
        foreach (var e in Rows<RegisteredTeam>())
            if (e.OfferingId is int id && (!offerings.TryGetValue(id, out var o) || !listings.TryGetValue(o.ListingId, out var l)
                || !registrations.TryGetValue(e.RegistrationId, out var r) || r.TournamentId != l.TournamentId))
                report.Block("foreign-registration-category", $"RegisteredTeams/{e.Id}");
        var contacts = Rows<OrganizationContact>().ToDictionary(c => c.Id);
        foreach (var o in Rows<ParticipationOffering>())
            if (o.CompetitionId is int competition && (!listings.TryGetValue(o.ListingId, out var l)
                || !tournaments.TryGetValue(l.TournamentId, out var parent) || !tournaments.TryGetValue(competition, out var target)
                || parent.OrganizationId != target.OrganizationId)) report.Block("foreign-competition", $"ParticipationOffering/{o.Id}");
        foreach (var a in Rows<ListingContact>())
            if (!listings.TryGetValue(a.ListingId, out var l) || !tournaments.TryGetValue(l.TournamentId, out var parent)
                || !contacts.TryGetValue(a.ContactId, out var c) || parent.OrganizationId != c.OrganizationId)
                report.Block("foreign-contact", $"ListingContact/{a.Id}");
        var teams = Rows<Team>().ToDictionary(t => t.Id);
        foreach (var e in Rows<RegisteredTeam>().Where(e => e.SportingTeamId.HasValue))
            if (!teams.TryGetValue(e.SportingTeamId!.Value, out var team)
                || !registrations.TryGetValue(e.RegistrationId, out var registration)
                || !tournaments.TryGetValue(team.TournamentId, out var cup) || cup.OrganizationId != registration.OrganizationId)
                report.Block("foreign-registration-team", $"RegisteredTeams/{e.Id}");
        var groups = Rows<TournamentGroup>().ToDictionary(g => g.Id);
        var players = Rows<Player>().ToDictionary(p => p.Id);
        var matches = Rows<Match>().ToDictionary(m => m.Id);
        bool OwnsTeam(int tournament, int? id) => id is null || teams.TryGetValue(id.Value, out var t) && t.TournamentId == tournament;
        bool OwnsGroup(int tournament, int? id) => id is null || groups.TryGetValue(id.Value, out var g) && g.TournamentId == tournament;
        foreach (var cup in Rows<Tournament>())
            if (!OwnsTeam(cup.Id, cup.FirstHomeTeamId)) report.Block("first-home-team", $"Tournaments/{cup.Id}");
        foreach (var team in teams.Values)
            if (!OwnsGroup(team.TournamentId, team.GroupId)) report.Block("foreign-group", $"Teams/{team.Id}");
        foreach (var m in matches.Values)
            if (!OwnsGroup(m.TournamentId, m.GroupId) || !OwnsTeam(m.TournamentId, m.HomeTeamId) || !OwnsTeam(m.TournamentId, m.AwayTeamId))
                report.Block("foreign-match-participant", $"Matches/{m.Id}");
        foreach (var e in Rows<MatchEvent>())
            if (!matches.TryGetValue(e.MatchId, out var m) || !OwnsTeam(m.TournamentId, e.TeamId)
                || e.TeamId != m.HomeTeamId && e.TeamId != m.AwayTeamId
                || e.PlayerId is int p && (!players.TryGetValue(p, out var player) || player.TeamId != e.TeamId))
                report.Block("invalid-event-attribution", $"MatchEvents/{e.Id}");
        if (Rows<Tournament>().GroupBy(t => t.Slug, StringComparer.Ordinal).Any(g => g.Count() > 1)) report.Block("duplicate-slug", "Tournaments");
        if (teams.Values.GroupBy(t => (t.TournamentId, t.Name)).Any(g => g.Count() > 1)) report.Block("duplicate-team-name", "Teams");
        if (Rows<RefreshToken>().GroupBy(t => t.TokenHash, StringComparer.Ordinal).Any(g => g.Count() > 1)) report.Block("duplicate-token-hash", "RefreshTokens");
        foreach (var receipt in Rows<CommandReceipt>())
        {
            var split = receipt.Id.IndexOf(':');
            if (split < 1 || split == receipt.Id.Length - 1 || !int.TryParse(receipt.Id[..split], out var user)
                || receipt.Id[..split] != user.ToString(CultureInfo.InvariantCulture) || receipt.Id.Length - split - 1 > 100
                || !Table<User>().Rows.ContainsKey(user) || receipt.RequestHash.Length != 64
                || !receipt.RequestHash.All(c => char.IsAsciiHexDigitUpper(c)) || receipt.StatusCode is < 200 or >= 400
                || !System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(receipt.ContentType, out _))
                report.Block("incompatible-receipt", "CommandReceipts");
        }
    }

    internal Dictionary<int, Dictionary<string, int>> TournamentCounts()
    {
        var teamCup = Rows<Team>().ToDictionary(t => t.Id, t => t.TournamentId);
        var matchCup = Rows<Match>().ToDictionary(m => m.Id, m => m.TournamentId);
        var counts = Rows<Tournament>().ToDictionary(c => c.Id, _ => new Dictionary<string, int>
            { ["Groups"] = 0, ["Teams"] = 0, ["Players"] = 0, ["Matches"] = 0, ["MatchEvents"] = 0 });
        foreach (var g in Rows<TournamentGroup>()) counts[g.TournamentId]["Groups"]++;
        foreach (var t in Rows<Team>()) counts[t.TournamentId]["Teams"]++;
        foreach (var p in Rows<Player>()) counts[teamCup[p.TeamId]]["Players"]++;
        foreach (var m in Rows<Match>()) counts[m.TournamentId]["Matches"]++;
        foreach (var e in Rows<MatchEvent>()) counts[matchCup[e.MatchId]]["MatchEvents"]++;
        return counts;
    }
}
