using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LigaCup.ApplicationService.Security;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "LigaCup";
    public string Audience { get; set; } = "LigaCup.Clients";
    public string Key { get; set; } = string.Empty;

    /// <summary>Short lived on purpose. The refresh token is what keeps someone signed in.</summary>
    public int ExpiryMinutes { get; set; } = 60;

    public int RefreshExpiryDays { get; set; } = 30;
}

public class AuthService(LigaCupContext dbContext, IOptions<JwtOptions> jwtOptions, ILogger<AuthService> logger)
{
    private static readonly string MissingUserHash = PasswordHasher.Hash(RefreshTokenGenerator.Create());
    private readonly JwtOptions options = jwtOptions.Value;

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default,
        Func<int, string?>? firstSignInProof = null)
    {
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        // Accepts the username or the email address, since people rarely remember which they registered with.
        var identifier = (request.Username ?? string.Empty).Trim().ToLower();

        var user = await dbContext.AvailableUsers.FirstOrDefaultAsync(
            candidate => candidate.IsActive
                && (candidate.Username.ToLower() == identifier
                    || (candidate.Email != null && candidate.Email.ToLower() == identifier)),
            cancellationToken);

        if (!PasswordHasher.Verify(request.Password, user?.PasswordHash ?? MissingUserHash) || user is null ||
            !await ConfirmFirstSignIn(user, firstSignInProof, cancellationToken))
        {
            logger.LogWarning("Failed login attempt.");
            return null;
        }

        user.LastLoginUtc = DateTime.UtcNow;

        var response = CreateToken(user, await IssueRefreshTokenAsync(user, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);

        return response;
    }

    // The mailbox owner may have confirmed an unsolicited signup. A password set before
    // verification must not work on its own until both proofs meet in the same browser.
    // Expiry closes this route. Only a secure credential reset may then remove the hold.
    private async Task<bool> ConfirmFirstSignIn(User user, Func<int, string?>? proof, CancellationToken ct)
    {
        var hold = await dbContext.AccountTokens.SingleOrDefaultAsync(
            t => t.UserId == user.Id && t.Purpose == AccountPurpose.FirstSignIn, ct);
        if (hold == null) return true;
        if (user.VerifiedUtc == null || hold.Address != user.EmailKey ||
            hold.ExpiresUtc <= dbContext.CapacityClock.GetUtcNow().UtcDateTime ||
            proof?.Invoke(user.Id) is not { Length: 64 } value ||
            hold.Digest != FirstSignInDigest(user.Id, value)) return false;
        dbContext.AccountTokens.Remove(hold);
        return true;
    }

    public static string FirstSignInDigest(int userId, string value) =>
        RefreshTokenGenerator.Hash($"LigaCup/first-sign-in/v1/{userId}/{value}");

    /// <summary>
    /// Swaps a refresh token for a new pair. The old token is revoked on use, so a stolen
    /// token stops working as soon as the real client refreshes.
    /// </summary>
    public async Task<AuthResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return null;
        }

        var hash = RefreshTokenGenerator.Hash(refreshToken);
        var now = DateTime.UtcNow;

        // Serialize token consumption with account revocation.
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);

        var stored = await dbContext.RefreshTokens
            .Include(token => token.User)
            .FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);

        if (stored?.User is null || !stored.IsActive(now) || !stored.User.CanSignIn(dbContext.CapacityClock.GetUtcNow().UtcDateTime))
        {
            logger.LogWarning("Rejected a refresh token that was expired, revoked or unknown.");
            return null;
        }

        stored.RevokedUtc = now;

        var response = CreateToken(stored.User, await IssueRefreshTokenAsync(stored.User, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);

        return response;
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = RefreshTokenGenerator.Hash(refreshToken);
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        var now = DateTime.UtcNow;
        await dbContext.RefreshTokens.Where(token => token.TokenHash == hash && token.RevokedUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedUtc, now), cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);
    }

    /// <summary>Every authenticated request must still belong to an active persisted session.</summary>
    public Task<bool> IsSessionValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var sessionHash = principal.FindFirstValue("session");
        if (!int.TryParse(userId, out var id) || string.IsNullOrEmpty(sessionHash)
            || !Enum.TryParse<UserRole>(principal.FindFirstValue(ClaimTypes.Role), out var role)) return Task.FromResult(false);
        var now = DateTime.UtcNow;
        return dbContext.RefreshTokens.AsNoTracking().AnyAsync(token => token.UserId == id
            && token.TokenHash == sessionHash && token.RevokedUtc == null && token.ExpiresUtc > now
            && dbContext.AvailableUsers.Any(u => u.Id == token.UserId && u.Role == role), cancellationToken);
    }

    private async Task<string> IssueRefreshTokenAsync(User user, CancellationToken cancellationToken)
    {
        var token = RefreshTokenGenerator.Create();

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = RefreshTokenGenerator.Hash(token),
            ExpiresUtc = DateTime.UtcNow.AddDays(Math.Max(1, options.RefreshExpiryDays))
        });

        await RemoveStaleTokensAsync(user.Id, cancellationToken);
        return token;
    }

    private async Task RemoveStaleTokensAsync(int userId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var revokedCutoff = now.AddDays(-1);

        var stale = await dbContext.RefreshTokens
            .Where(token => token.UserId == userId
                && (token.ExpiresUtc < now || (token.RevokedUtc != null && token.RevokedUtc < revokedCutoff)))
            .ToListAsync(cancellationToken);

        dbContext.RefreshTokens.RemoveRange(stale);
    }

    private AuthResponse CreateToken(User user, string refreshToken)
    {
        var expiresUtc = DateTime.UtcNow.AddMinutes(options.ExpiryMinutes);
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("session", RefreshTokenGenerator.Hash(refreshToken)),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            expires: expiresUtc,
            signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));

        return new AuthResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresUtc,
            user.Username,
            user.Role.ToString(),
            refreshToken,
            Appearance.For(user));
    }
}
