using System.Security.Claims;
using System.Security.Cryptography;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static LigaCup.API.Endpoints.RegistrationEndpoints;

namespace LigaCup.API.Endpoints;

public record PersonalInfo(string FirstName, string LastName, string? Phone);
public record Signup(PersonalInfo Person, string Email, string Password, string Confirmation, TeamProfile Team, string Language);
public record MailRequest(string Email, string Language, string? Password);
public record AccountProof(string Token, string Password, string? Confirmation)
{
    public override string ToString() => "Account proof";
}
public record Verification(string Token, string? RefreshToken)
{
    public override string ToString() => "Account verification";
}
public record PasswordChange(string Password, string NewPassword, string Confirmation);

public static class AccountEndpoints
{
    internal static int AccountId(this HttpContext http) => int.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    internal static User Account(this HttpContext http) => (User)http.Items[typeof(User)]!;
    internal static DateTime Now(this LigaCupContext db) => db.CapacityClock.GetUtcNow().UtcDateTime;
    private static RequestValidationException Invalid(string name) => new(name, "invalid");

    public static void MapAccounts(this WebApplication app)
    {
        var launch = app.Services.GetRequiredService<AccountLaunch>();
        var recovery = launch.Local && app.Services.GetRequiredService<RegistrationLaunch>().PublicEnabled;
        app.MapGet("/api/account/availability", (HttpContext http) => new
        {
            enabled = launch.Allows(http), staging = launch.Staging, guestRecovery = recovery && launch.Allows(http)
        });
        if (!launch.Enabled) return;
        var capture = launch.Staging ? app.Services.GetRequiredService<StagingCapture>() : null;
        if (capture != null)
            app.MapPost("/api/account/staging-mail", capture.Take).RequireRateLimiting("account")
                .WithMetadata(new RequestSizeLimitAttribute(1024)).ExcludeFromDescription();
        var group = app.MapGroup("/api/account").WithMetadata(new RequestSizeLimitAttribute(8192));
        group.AddEndpointFilter(async (invocation, next) =>
        {
            var http = invocation.HttpContext;
            if (!launch.Allows(http)) return Results.NotFound();
            var db = http.RequestServices.GetRequiredService<LigaCupContext>();
            var ct = http.RequestAborted;
            var write = !HttpMethods.IsGet(http.Request.Method);
            await using var tx = write ? await db.BeginWriteAsync(ct) : null;
            if (http.GetEndpoint()!.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() != null)
            {
                if (write && !await http.RequestServices.GetRequiredService<AuthService>().IsSessionValidAsync(http.User, ct))
                    return Results.Unauthorized();
                var user = await db.AvailableUsers.SingleOrDefaultAsync(u => u.Id == http.AccountId(), ct);
                if (user == null) return Results.Unauthorized();
                http.Items[typeof(User)] = user;
            }
            var result = await next(invocation);
            if (write && result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 })
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitOwnedAsync(ct);
                if (http.Items[typeof(StagingCapture)] is User secured)
                    http.RequestServices.GetRequiredService<Hubs.AccountConnections>().Disconnect(secured.Id);
                // Always issue the same opaque correlation header, including unknown and throttled requests.
                var mail = http.Items[typeof(Notification)] as Notification;
                if (capture != null && result is IStatusCodeHttpResult { StatusCode: 202 })
                    http.Response.Headers["X-LigaCup-Mail-Request"] = mail?.Id ?? Guid.NewGuid().ToString("N");
                if (mail != null)
                {
                    capture?.RememberSignup(http, Enum.Parse<AccountPurpose>(mail.Kind.ToString()), mail.UserId!.Value);
                    await MailWorker.TestCapture(http, mail);
                }
                if (capture != null && http.Items[typeof(StagingCapture)] is User verified)
                    capture.Remember(http, verified);
            }
            return result;
        });
        var open = group.MapGroup("").RequireRateLimiting("account");
        open.MapPost("/signup", Create);
        open.MapPost("/helper/inspect", MatchDuties.Invitation);
        open.MapPost("/helper/accept", MatchDuties.Invitation);
        open.MapPost("/resend", (MailRequest input, HttpContext h, LigaCupContext db) => Request(input, AccountPurpose.Verify, h, db));
        open.MapPost("/forgot", (MailRequest input, HttpContext h, LigaCupContext db) => Request(input, AccountPurpose.Reset, h, db));
        open.MapPost("/verify", Verify);
        open.MapPost("/reset", (AccountProof input, HttpContext h, LigaCupContext db) => Consume(input, AccountPurpose.Reset, h, db));
        open.MapPost("/confirm-email", (AccountProof input, HttpContext h, LigaCupContext db) => Consume(input, AccountPurpose.ChangeEmail, h, db));

        var mine = group.MapGroup("").RequireAuthorization();
        mine.MapGet("/", (HttpContext h) =>
        {
            var u = h.Account();
            return Results.Ok(new { u.FirstName, u.LastName, u.Email, u.Phone, u.VerifiedUtc, u.Username });
        });
        mine.MapPut("/profile", (PersonalInfo input, HttpContext h) =>
        {
            SetPerson(h.Account(), input);
            return Results.NoContent();
        });
        mine.MapPost("/email", async (MailRequest input, HttpContext h, LigaCupContext db) =>
        {
            var user = h.Account();
            Reauthenticate(user, input.Password);
            var email = Email(input.Email);
            if (!await Taken(db, email, user.Id))
                await Issue(user, email, AccountPurpose.ChangeEmail, input.Language, h, db);
            return Results.Accepted();
        }).RequireRateLimiting("account");
        mine.MapPost("/password", async (PasswordChange input, HttpContext h, LigaCupContext db) =>
        {
            var user = h.Account();
            Reauthenticate(user, input.Password);
            user.PasswordHash = Password(input.NewPassword, input.Confirmation);
            await Revoke(user.Id, db);
            h.Items[typeof(StagingCapture)] = user;
            return Results.NoContent();
        }).RequireRateLimiting("account");
        mine.MapManagedTeams();
        if (launch.Staging && app.Services.GetRequiredService<OrganizerPolicy>().External)
            mine.MapPost("/staging-organization", CreateTestOrganization).RequireRateLimiting("account").ExcludeFromDescription();
    }

    private static async Task<IResult> CreateTestOrganization(HttpContext http, LigaCupContext db, CancellationToken ct)
    {
        var user = http.Account();
        if (user.VerifiedUtc == null) return Results.Forbid();
        // Self-service is limited to a new, isolated workspace. Never accept an existing ID or role.
        if (await db.OrganizationMemberships.AnyAsync(m => m.UserId == user.Id && m.IsActive &&
            m.Organization.IsActive && m.Role != OrganizationRole.Viewer, ct)) return Results.Conflict();
        var organization = new Organization { Name = $"Staging · {user.FirstName ?? user.Username}",
            Slug = "staging-" + Guid.NewGuid().ToString("N") };
        db.OrganizationMemberships.Add(new OrganizationMembership { Organization = organization,
            UserId = user.Id, Role = OrganizationRole.Owner });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { organization.Id });
    }

    internal static void SetPerson(User user, PersonalInfo? person)
    {
        user.FirstName = Text(person?.FirstName, "firstName", 60);
        user.LastName = Text(person?.LastName, "lastName", 60);
        if (user.FirstName!.Length + user.LastName!.Length > 119) throw Invalid("lastName");
        user.Phone = Text(person?.Phone, "phone", 40, false);
        if (user.Phone is { } phone && (phone.Count(char.IsAsciiDigit) < 4 ||
            phone.Any(c => !char.IsAsciiDigit(c) && !"+() .-/".Contains(c)))) throw Invalid("phone");
    }

    internal static string Email(string? value)
    {
        var email = Text(value, "email", 200)!.ToLowerInvariant();
        if (!AccountAddress.Valid(email)) throw Invalid("email");
        return email;
    }

    internal static string Password(string? password, string? confirmation)
    {
        if (!NewPasswordPolicy.Accepts(password) || password != confirmation) throw Invalid("password");
        return PasswordHasher.Hash(password);
    }

    private static void Reauthenticate(User user, string? current)
    {
        if (current == null || !PasswordHasher.Verify(current, user.PasswordHash)) throw Invalid("currentPassword");
    }

    internal static Task<bool> Taken(LigaCupContext db, string email, int except = 0) =>
        db.Users.AnyAsync(u => u.Id != except && (u.Username.ToLower() == email || u.EmailKey == email ||
            u.Email != null && u.Email.ToLower() == email));

    private static async Task<IResult> Create(Signup input, LigaCupContext db, HttpContext h)
    {
        var address = Email(input.Email);
        var user = new User { Username = "lc-" + Guid.NewGuid().ToString("N"), Email = address, EmailKey = address };
        SetPerson(user, input.Person);
        var team = ManagedTeams.Build(input.Team, Guid.NewGuid().ToString("N"), db.Now());
        user.PasswordHash = Password(input.Password, input.Confirmation);
        if (await Taken(db, address)) return Results.Accepted();
        db.Users.Add(user);
        await db.SaveChangesAsync(h.RequestAborted);
        ManagedTeams.Add(db, team, user.Id);
        await Issue(user, address, AccountPurpose.Verify, input.Language, h, db);
        return Results.Accepted();
    }

    private static async Task<IResult> Request(MailRequest input, AccountPurpose purpose, HttpContext h, LigaCupContext db)
    {
        var email = Email(input.Email);
        var candidates = await db.AvailableUsers.Where(u => u.Email != null && u.Email.ToLower() == email)
            .Take(2).ToListAsync(h.RequestAborted);
        if (candidates is [var user] && (user.VerifiedUtc == null) == (purpose == AccountPurpose.Verify)
            && !await Taken(db, email, user.Id))
        {
            if (h.RequestServices.GetService<StagingCapture>() is { } staging &&
                !(purpose == AccountPurpose.Reset ? staging.CanRecover(h, user) : staging.CanResend(h, user)))
                return Results.Accepted();
            await Issue(user, email, purpose, input.Language, h, db);
        }
        return Results.Accepted();
    }

    private static string Digest(AccountPurpose purpose, string token) =>
        RefreshTokenGenerator.Hash($"LigaCup/account/v1/{purpose}/{token}");

    internal static async Task Issue(User user, string address, AccountPurpose purpose, string language, HttpContext h, LigaCupContext db)
    {
        var settings = h.RequestServices.GetRequiredService<AccountLaunch>();
        var now = db.Now();
        var previous = db.AccountTokens.Where(t => t.UserId == user.Id && t.Purpose == purpose);
        if (await previous.AnyAsync(t => t.IssuedUtc > now.AddMinutes(-1)) ||
            await previous.CountAsync(t => t.IssuedUtc > now.AddHours(-1)) >= 5) return;
        // Expired short reset proofs still count towards the rolling issuance limit.
        await previous.Where(t => t.ExpiresUtc <= now && t.IssuedUtc <= now.AddHours(-1)).ExecuteDeleteAsync();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var minutes = purpose == AccountPurpose.Reset ? settings.ResetMinutes : 1440;
        var grant = new AccountToken { UserId = user.Id, Address = address, Digest = Digest(purpose, token),
            IssuedUtc = now, ExpiresUtc = now.AddMinutes(minutes), Purpose = purpose };
        db.AccountTokens.Add(grant);
        h.Items[typeof(Notification)] = await h.RequestServices.GetRequiredService<MailEvents>()
            .Account(db, grant, token, language, user.Email, h, h.RequestAborted);
    }

    private static async Task<AccountToken> Proof(string token, AccountPurpose purpose, HttpContext h, LigaCupContext db)
    {
        if (token is not { Length: 64 }) throw Invalid("token");
        var hash = Digest(purpose, token);
        var proof = await db.AccountTokens.Include(t => t.User).SingleOrDefaultAsync(t =>
            t.Digest == hash && t.Purpose == purpose && db.AvailableUsers.Any(u => u.Id == t.UserId), h.RequestAborted);
        if (proof == null || proof.ExpiresUtc <= db.Now() || await Taken(db, proof.Address, proof.UserId)) throw Invalid("token");
        if (purpose != AccountPurpose.ChangeEmail && proof.Address != proof.User.Email?.ToLowerInvariant()) throw Invalid("token");
        return proof;
    }

    private static bool SecureCookie(HttpContext http) =>
        http.Request.IsHttps || !http.RequestServices.GetRequiredService<AccountLaunch>().Local;
    internal static string FirstSignInCookie(HttpContext http, int id) =>
        (SecureCookie(http) ? "__Host-" : "") + "LigaCupFirstSignIn-" + id;

    internal static void ClearFirstSignInCookie(HttpContext http, int id)
    {
        var name = FirstSignInCookie(http, id);
        if (http.Request.Cookies.ContainsKey(name))
            http.Response.Cookies.Delete(name, new CookieOptions { Secure = SecureCookie(http), HttpOnly = true,
                SameSite = SameSiteMode.Strict, Path = "/" });
    }

    private static async Task<IResult> Verify(Verification input, HttpContext h, LigaCupContext db, AuthService auth)
    {
        var proof = await Proof(input.Token, AccountPurpose.Verify, h, db);
        var user = proof.User;
        if (user.VerifiedUtc != null) throw Invalid("token");

        // Check the bearer again under the write lock. Only its corresponding refresh
        // secret can rotate an existing session. The email link cannot mint one.
        var current = h.User.FindFirstValue("session");
        var rotate = h.User.Identity?.IsAuthenticated == true && h.AccountId() == user.Id &&
            input.RefreshToken is { Length: > 0 } && current == RefreshTokenGenerator.Hash(input.RefreshToken) &&
            await auth.IsSessionValidAsync(h.User, h.RequestAborted);
        // An existing provisioned identity must not become recoverable by a stale mailbox.
        if (!rotate && (user.Role != UserRole.Viewer || !user.Username.StartsWith("lc-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(user.Username.AsSpan(3), "N", out _) ||
            await db.OrganizationMemberships.AnyAsync(m => m.UserId == user.Id)))
            throw Invalid("signInFirst");

        user.EmailKey = user.Email = proof.Address;
        user.VerifiedUtc = db.Now();
        await Revoke(user.Id, db, rotate ? current : null);
        h.Items[typeof(StagingCapture)] = user;
        if (rotate)
        {
            var session = await auth.RefreshAsync(input.RefreshToken!, h.RequestAborted);
            if (session == null) throw Invalid("signInFirst");
            return Results.Ok(new { session });
        }

        // An unsolicited signup must never activate the registrant's password in
        // another browser. Only the verifier gets this second, non-login capability.
        var value = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var lifetime = TimeSpan.FromDays(30);
        db.AccountTokens.Add(new AccountToken {
            Digest = AuthService.FirstSignInDigest(user.Id, value), UserId = user.Id,
            Purpose = AccountPurpose.FirstSignIn, Address = proof.Address,
            IssuedUtc = db.Now(), ExpiresUtc = db.Now() + lifetime
        });
        h.Response.Cookies.Append(FirstSignInCookie(h, user.Id), value,
            new CookieOptions { HttpOnly = true, Secure = SecureCookie(h), SameSite = SameSiteMode.Strict, Path = "/", MaxAge = lifetime });
        return Results.NoContent();
    }

    private static async Task<IResult> Consume(AccountProof input, AccountPurpose purpose, HttpContext h, LigaCupContext db)
    {
        var proof = await Proof(input.Token, purpose, h, db);
        var user = proof.User;
        if (purpose == AccountPurpose.Reset)
        {
            if (user.VerifiedUtc == null) throw Invalid("token");
            user.PasswordHash = Password(input.Password, input.Confirmation);
            ClearFirstSignInCookie(h, user.Id);
        }
        else
        {
            Reauthenticate(user, input.Password);
            user.EmailKey = user.Email = proof.Address;
            user.VerifiedUtc = db.Now();
        }
        await Revoke(user.Id, db);
        h.Items[typeof(StagingCapture)] = user;
        return Results.NoContent();
    }

    private static async Task Revoke(int id, LigaCupContext db, string? rotating = null)
    {
        await MailEvents.CancelProofs(db, db.Set<Notification>().Where(n => n.UserId == id), CancellationToken.None);
        await db.AccountTokens.Where(t => t.UserId == id).ExecuteDeleteAsync();
        var now = db.Now();
        await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedUtc == null && (rotating == null || t.TokenHash != rotating))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now));
    }
}
