using System.Collections.Concurrent;
using LigaCup.ApplicationService.Security;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Services;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace LigaCup.API.Hubs;

// Only authenticated connections need revocation. Guest publication subscriptions stay public.
public sealed class AccountConnections
{
    private readonly ConcurrentDictionary<string, (int User, Action Abort)> connections = new();
    public void Add(int user, HubCallerContext context) => connections[context.ConnectionId] = (user, context.Abort);
    public void Remove(string id) => connections.TryRemove(id, out _);
    public void Disconnect(int user)
    {
        foreach (var pair in connections)
            if (pair.Value.User == user && connections.TryRemove(pair.Key, out var connection)) connection.Abort();
    }
}

public class LiveHub(LigaCupContext db, AuthService auth, AccountConnections connections) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (int.TryParse(Context.UserIdentifier, out var user))
        {
            // Register before checking so a concurrent commit cannot miss this connection.
            connections.Add(user, Context);
            if (!await auth.IsSessionValidAsync(Context.User!, Context.ConnectionAborted)) Context.Abort();
        }
        else if (Context.GetHttpContext() is { } h &&
            (h.Request.Query.ContainsKey("access_token") || h.Request.Headers.Authorization.ToString().StartsWith("Bearer ")))
            Context.Abort();
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? error)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(error);
    }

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
            || !await auth.IsSessionValidAsync(Context.User!, Context.ConnectionAborted)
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
