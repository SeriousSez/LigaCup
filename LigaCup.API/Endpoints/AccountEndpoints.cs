using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static LigaCup.API.Endpoints.RegistrationEndpoints;

namespace LigaCup.API.Endpoints;

public record PersonalInfo(string FirstName, string LastName, string? Phone);
public record Signup(PersonalInfo Person, string Email, string Password, string Confirmation, TeamProfile Team, string Language);
public record MailRequest(string Email, string Language, string? Password);
public record AccountProof(string Token, string Password, string? Confirmation);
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
        app.MapGet("/api/account/availability", (HttpContext http) => new { enabled = launch.Allows(http) });
        if (!launch.Enabled) return;
        if (launch.Acceptance != null)
        {
            var capture = app.Services.GetRequiredService<StagingCapture>();
            app.MapPost("/api/staging/participant-capture", capture.Take)
                .WithMetadata(new RequestSizeLimitAttribute(1024)).ExcludeFromDescription();
        }
        var group = app.MapGroup("/api/account").WithMetadata(new RequestSizeLimitAttribute(8192));
        group.AddEndpointFilter(async (invocation, next) =>
        {
            var http = invocation.HttpContext;
            if (!launch.Allows(http)) return Results.NotFound();
            if (launch.Acceptance is { } scope)
            {
                foreach (var address in invocation.Arguments.Select(a => a switch
                    { Signup s => s.Email, MailRequest m => m.Email, _ => null }).OfType<string>())
                    if (!scope.Recipient(address.Trim().ToLowerInvariant())) return Results.NotFound();
            }
            var db = http.RequestServices.GetRequiredService<LigaCupContext>();
            var ct = http.RequestAborted;
            var write = !HttpMethods.IsGet(http.Request.Method);
            await using var tx = write ? await db.BeginWriteAsync(ct) : null;
            if (http.GetEndpoint()!.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() != null)
            {
                if (write && !await http.RequestServices.GetRequiredService<AuthService>().IsSessionValidAsync(http.User, ct))
                    return Results.Unauthorized();
                var user = await db.Users.SingleAsync(u => u.Id == http.AccountId() && u.IsActive, ct);
                if (launch.Acceptance?.Participant(user) == false) return Results.NotFound();
                http.Items[typeof(User)] = user;
            }
            var result = await next(invocation);
            if (write && result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 })
            {
                await db.SaveChangesAsync(ct);
                await tx.CommitOwnedAsync(ct);
                if (http.Items[typeof(AccountMessage)] is AccountMessage message)
                    http.RequestServices.GetRequiredService<IAccountMail>().Enqueue(message);
            }
            return result;
        });
        var open = group.MapGroup("").RequireRateLimiting("account");
        open.MapPost("/signup", Create);
        open.MapPost("/resend", (MailRequest input, HttpContext h, LigaCupContext db) => Request(input, AccountPurpose.Verify, h, db));
        open.MapPost("/forgot", (MailRequest input, HttpContext h, LigaCupContext db) => Request(input, AccountPurpose.Reset, h, db));
        open.MapPost("/verify", (AccountProof input, HttpContext h, LigaCupContext db) => Consume(input, AccountPurpose.Verify, h, db));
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
            return Results.NoContent();
        }).RequireRateLimiting("account");
        mine.MapManagedTeams();
    }

    private static void SetPerson(User user, PersonalInfo? person)
    {
        user.FirstName = Text(person?.FirstName, "firstName", 60);
        user.LastName = Text(person?.LastName, "lastName", 60);
        if (user.FirstName!.Length + user.LastName!.Length > 119) throw Invalid("lastName");
        user.Phone = Text(person?.Phone, "phone", 40, false);
        if (user.Phone is { } phone && (phone.Count(char.IsAsciiDigit) < 4 ||
            phone.Any(c => !char.IsAsciiDigit(c) && !"+() .-/".Contains(c)))) throw Invalid("phone");
    }

    private static string Email(string? value)
    {
        var email = Text(value, "email", 200)!.ToLowerInvariant();
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || !address.Host.Contains('.') ||
            email.Any(char.IsControl)) throw Invalid("email");
        return email;
    }

    private static string Password(string? password, string? confirmation)
    {
        if (!NewPasswordPolicy.Accepts(password) || password != confirmation) throw Invalid("password");
        return PasswordHasher.Hash(password);
    }

    private static void Reauthenticate(User user, string? current)
    {
        if (current == null || !PasswordHasher.Verify(current, user.PasswordHash)) throw Invalid("currentPassword");
    }

    private static Task<bool> Taken(LigaCupContext db, string email, int except = 0) =>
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
        var candidates = await db.Users.Where(u => u.IsActive && u.Email != null && u.Email.ToLower() == email)
            .Take(2).ToListAsync(h.RequestAborted);
        if (candidates is [var user] && (user.VerifiedUtc == null) == (purpose == AccountPurpose.Verify)
            && !await Taken(db, email, user.Id))
            await Issue(user, email, purpose, input.Language, h, db);
        return Results.Accepted();
    }

    private static string Digest(AccountPurpose purpose, string token) =>
        RefreshTokenGenerator.Hash($"LigaCup/account/v1/{purpose}/{token}");

    private static async Task Issue(User user, string address, AccountPurpose purpose, string language, HttpContext h, LigaCupContext db)
    {
        var settings = h.RequestServices.GetRequiredService<AccountLaunch>();
        if (settings.Acceptance is { } scope && (!scope.Participant(user) || !scope.Recipient(address))) return;
        var now = db.Now();
        var previous = db.AccountTokens.Where(t => t.UserId == user.Id && t.Purpose == purpose);
        if (await previous.AnyAsync(t => t.IssuedUtc > now.AddMinutes(-1)) ||
            await previous.CountAsync(t => t.IssuedUtc > now.AddHours(-1)) >= 5) return;
        await previous.Where(t => t.ExpiresUtc <= now).ExecuteDeleteAsync();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var minutes = purpose == AccountPurpose.Reset ? settings.ResetMinutes : 1440;
        db.AccountTokens.Add(new AccountToken { UserId = user.Id, Address = address, Digest = Digest(purpose, token),
            IssuedUtc = now, ExpiresUtc = now.AddMinutes(minutes), Purpose = purpose });
        var route = purpose switch { AccountPurpose.Verify => "verify", AccountPurpose.ChangeEmail => "confirm-email", _ => "reset" };
        var link = $"{settings.Origin}/account/{route}#{token}";
        h.Items[typeof(AccountMessage)] = AccountDelivery.Template(address, purpose, language, link, minutes);
    }

    private static async Task<IResult> Consume(AccountProof input, AccountPurpose purpose, HttpContext h, LigaCupContext db)
    {
        if (input.Token is not { Length: 64 }) throw Invalid("token");
        var hash = Digest(purpose, input.Token);
        var proof = await db.AccountTokens.Include(t => t.User).SingleOrDefaultAsync(t =>
            t.Digest == hash && t.Purpose == purpose && t.User.IsActive, h.RequestAborted);
        if (proof == null || proof.ExpiresUtc <= db.Now() || await Taken(db, proof.Address, proof.UserId)) throw Invalid("token");
        var user = proof.User;
        if (h.RequestServices.GetRequiredService<AccountLaunch>().Acceptance is { } scope &&
            (!scope.Participant(user) || !scope.Recipient(proof.Address) || proof.IssuedUtc < scope.Start.UtcDateTime))
            throw Invalid("token");
        if (purpose != AccountPurpose.ChangeEmail && proof.Address != user.Email?.ToLowerInvariant()) throw Invalid("token");
        if (purpose == AccountPurpose.Reset)
        {
            if (user.VerifiedUtc == null) throw Invalid("token");
            user.PasswordHash = Password(input.Password, input.Confirmation);
        }
        else
        {
            Reauthenticate(user, input.Password);
            if (purpose == AccountPurpose.Verify && user.VerifiedUtc != null) throw Invalid("token");
            user.EmailKey = user.Email = proof.Address;
            user.VerifiedUtc = db.Now();
        }
        await Revoke(user.Id, db);
        return Results.NoContent();
    }

    private static async Task Revoke(int id, LigaCupContext db)
    {
        await db.AccountTokens.Where(t => t.UserId == id).ExecuteDeleteAsync();
        var now = db.Now();
        await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now));
    }
}
