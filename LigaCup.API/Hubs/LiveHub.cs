using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Services;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace LigaCup.API.Hubs;

public class LiveHub(LigaCupContext db) : Hub
{
    internal static string PublicGroup(int id) => $"published:{id}";
    internal static string PrivateGroup(int id) => $"workspace:{id}";

    public async Task JoinTournament(string slug)
    {
        var id = await db.PublishedTournaments.Where(t => t.Slug == slug).Select(t => (int?)t.Id).SingleOrDefaultAsync();
        if (id == null) throw new HubException("Tournament unavailable.");
        await Groups.AddToGroupAsync(Context.ConnectionId, PublicGroup(id.Value));
    }

    public async Task JoinWorkspace(string slug, int organizationId)
    {
        if (!int.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || !await db.OrganizationMemberships.AnyAsync(m => m.OrganizationId == organizationId && m.UserId == userId &&
                m.IsActive && m.User.IsActive && m.Organization.IsActive)) throw new HubException("Workspace unavailable.");
        var id = await db.Tournaments.Where(t => t.OrganizationId == organizationId && t.Slug == slug)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync();
        if (id == null) throw new HubException("Workspace unavailable.");
        await Groups.AddToGroupAsync(Context.ConnectionId, PrivateGroup(id.Value));
    }

    public async Task LeaveTournament(string slug)
    {
        var id = await db.Tournaments.Where(t => t.Slug == slug).Select(t => t.Id).SingleOrDefaultAsync();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, PublicGroup(id));
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, PrivateGroup(id));
    }
}

public class SignalRLiveUpdateBroadcaster(IHubContext<LiveHub> hub, IServiceScopeFactory scopes) : ILiveUpdateBroadcaster
{
    public virtual async Task BroadcastAsync(LiveUpdateDto update, CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
        // Serialize the visibility decision and send with publication and organization changes.
        await using var tx = await db.BeginWriteAsync(cancellationToken);
        var id = update.Match.TournamentId;
        var visibility = await db.PublishedTournaments.Where(t => t.Id == id && t.Slug == update.Slug)
            .Select(t => new { t.HideMatchAddresses, t.TrackPlayers }).SingleOrDefaultAsync(cancellationToken);
        if (visibility != null)
            await hub.Clients.Group(LiveHub.PublicGroup(id)).SendAsync("liveUpdate",
                PublicSport.Update(update, visibility.HideMatchAddresses, visibility.TrackPlayers), cancellationToken);
        // Private clients refetch through current session and membership authorization.
        await hub.Clients.Group(LiveHub.PrivateGroup(id)).SendAsync("workspaceChanged", cancellationToken);
        await tx.CommitOwnedAsync(cancellationToken);
    }
}
