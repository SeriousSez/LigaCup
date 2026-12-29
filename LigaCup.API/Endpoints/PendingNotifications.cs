using LigaCup.API.Hubs;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Services;
using Microsoft.AspNetCore.SignalR;

namespace LigaCup.API.Endpoints;

public sealed class PendingNotifications(SignalRLiveUpdateBroadcaster broadcaster, ILogger<PendingNotifications> logger,
    IHubContext<LiveHub> hub) : ILiveUpdateBroadcaster
{
    private readonly List<LiveUpdateDto> pending = [];
    public Task BroadcastAsync(LiveUpdateDto update, CancellationToken cancellationToken = default)
    { pending.Add(update); return Task.CompletedTask; }

    public async Task FlushAsync(int? publicId)
    {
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
        pending.Clear();
    }
}
