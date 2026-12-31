using LigaCup.API.Hubs;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Services;
using Microsoft.AspNetCore.SignalR;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public sealed class PendingNotifications(SignalRLiveUpdateBroadcaster broadcaster, ILogger<PendingNotifications> logger,
    IHubContext<LiveHub> hub, IServiceScopeFactory scopes, AccountConnections connections) : ILiveUpdateBroadcaster
{
    internal HashSet<int> Disconnect { get; } = [];
    internal HashSet<int> Users { get; } = [];
    internal int? ChangedTournament { get; set; }
    private readonly List<LiveUpdateDto> pending = [];
    public Task BroadcastAsync(LiveUpdateDto update, CancellationToken cancellationToken = default)
    { pending.Add(update); return Task.CompletedTask; }

    public async Task FlushAsync(int? publicId)
    {
        foreach (var user in Disconnect) connections.Disconnect(user);
        if (publicId is int id && (pending.Count == 0 || pending.Count > 1))
        {
            try { await hub.Clients.Group(LiveHub.PublicGroup(id)).SendAsync("tournamentChanged", id); }
            catch (Exception error) { logger.LogWarning(error, "Public refresh notification failed for {Id}", id); }
        }
        foreach (var update in pending)
        {
            try { await broadcaster.BroadcastAsync(update, CancellationToken.None); }
            catch (Exception error) { logger.LogWarning(error, "Saved match {MatchId}; live notification failed. Clients can reload.", update.Match.Id); }
        }
        // Never subscribe helpers to a tournament group. Send only an empty invalidation
        // to the current accounts. The subsequent read checks all scopes again.
        try
        {
            if (pending.Count != 0 || ChangedTournament != null)
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
                var ids = pending.Select(u => u.Match.TournamentId).Append(ChangedTournament ?? 0).Distinct().ToArray();
                var duties = await db.ActiveDuties().Where(d => ids.Contains(d.TournamentId)).WithTargets().AsNoTracking().ToListAsync();
                foreach (var d in duties)
                    if (d.TournamentId == ChangedTournament || pending.Any(u => u.Match.TournamentId == d.TournamentId &&
                        (u.Match.Status == Domain.Enums.MatchStatus.Finished || d.Covers(new Domain.Entities.Match {
                            TournamentId = d.TournamentId, Id = u.Match.Id, PitchLabel = u.Match.PitchLabel, PitchNumber = u.Match.PitchNumber }))))
                        Users.Add(d.UserId!.Value);
                var organizers = await (from m in db.OrganizationMemberships join t in db.Tournaments
                    on m.OrganizationId equals t.OrganizationId where ids.Contains(t.Id) && m.IsActive && db.AvailableUsers.Any(u => u.Id == m.UserId) && m.Organization.IsActive
                    select m.UserId).Distinct().ToListAsync();
                Users.UnionWith(organizers);
            }
            if (Users.Count > 0) await hub.Clients.Users(Users.Select(id => id.ToString())).SendAsync("matchDayChanged");
        }
        catch (Exception error) { logger.LogWarning(error, "Match day refresh unavailable."); }
        pending.Clear();
    }
}
