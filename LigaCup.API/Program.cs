using System.Text;
using System.Reflection;
using System.Text.Json.Serialization;
using LigaCup.API;
using LigaCup.API.Endpoints;
using LigaCup.API.Hubs;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using LigaCup.Infrastructure.Extensions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var hosted = builder.Environment.IsProduction() || builder.Environment.IsStaging()
    ? HostedDatabase.For(builder.Environment.EnvironmentName) : null;
string? releaseId = null;
if (hosted != null)
{
    var connection = hosted.Validate(builder.Configuration);
    builder.Configuration["ConnectionStrings:LigaCupMySql"] = connection.ConnectionString;
    releaseId = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "release-id.txt")).Trim();
    var expectedRelease = builder.Environment.IsStaging()
        ? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().SingleOrDefault(a => a.Key == "LigaCupRelease")?.Value
        : builder.Configuration["Release:Id"];
    if (string.IsNullOrEmpty(releaseId) || releaseId != expectedRelease
        || builder.Configuration["Jwt:Issuer"] != "LigaCup." + hosted.Environment
        || builder.Configuration["Jwt:Audience"] != "LigaCup.Clients." + hosted.Environment
        || builder.Configuration["AllowedHosts"] != hosted.ApiHost)
        throw new InvalidOperationException("Invalid hosted release or authentication configuration.");
    builder.Configuration["Release:Id"] = releaseId;
}

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));

builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Enums travel as strings so the Angular client can compare against readable values.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddLigaCupPersistence(builder.Configuration);
builder.Services.AddScoped<TournamentService>();
builder.Services.AddScoped<MatchService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<SignalRLiveUpdateBroadcaster>();
builder.Services.AddScoped<PendingNotifications>();
builder.Services.AddScoped<ILiveUpdateBroadcaster>(sp => sp.GetRequiredService<PendingNotifications>());

builder.Services.AddSignalR().AddJsonProtocol(options =>
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    if (hosted != null) throw new InvalidOperationException("Hosted JWT signing configuration is missing.");
    jwtKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));

    builder.Configuration["Jwt:Key"] = jwtKey;
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "LigaCup",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "LigaCup.Clients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var auth = context.HttpContext.RequestServices.GetRequiredService<AuthService>();
                if (context.Principal is null || !await auth.IsSessionValidAsync(context.Principal, context.HttpContext.RequestAborted))
                    context.Fail("The session is no longer active.");
            },
            OnMessageReceived = context =>
            {
                // Browsers cannot attach an Authorization header to a WebSocket handshake.
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options => options.AddLigaCupPolicies());

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (builder.Environment.IsDevelopment())
    {
        policy.SetIsOriginAllowed(origin =>
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttp &&
            uri.Port == 4200);
    }
    else
    {
        policy.WithOrigins(allowedOrigins);
    }

    policy.AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials();
}));

if (builder.Environment.IsStaging()) builder.AddStagingAccess();
var app = builder.Build();

app.UseRequestErrors();
app.UseCors();
if (app.Environment.IsStaging()) app.UseStagingAccess();
if (hosted != null)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Method is not ("GET" or "HEAD" or "OPTIONS")
            && File.Exists(Path.Combine(AppContext.BaseDirectory, "release-readonly.flag")))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }
        await next();
    });
}
// On a fresh host, the first upload must be visible to the running file provider.
if (string.IsNullOrEmpty(app.Environment.WebRootPath))
{
    var webRoot = Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "wwwroot"));
    var files = new PhysicalFileProvider(webRoot.FullName);
    app.Environment.WebRootPath = webRoot.FullName;
    app.Environment.WebRootFileProvider = files;
    app.Lifetime.ApplicationStopped.Register(files.Dispose);
}
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseEditingCommands();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", utc = DateTime.UtcNow }));
if (hosted != null)
{
    app.MapGet("/api/ready", async (LigaCupContext db, HttpResponse response) =>
    {
        response.Headers.CacheControl = "no-store";
        try
        {
            var migration = await hosted.Ready((MySqlLigaCupContext)db);
            return Results.Ok(new { release = releaseId, environment = hosted.Environment, migration });
        }
        catch { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    });
}
app.MapAuthEndpoints();
app.MapTournamentEndpoints();
app.MapLiveEndpoints();
app.MapUserEndpoints();
app.MapHub<LiveHub>("/hubs/live");

await InitializeDatabaseAsync(app, hosted);

app.Run();

static async Task InitializeDatabaseAsync(WebApplication app, HostedDatabase? hosted)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
        if (hosted != null) await hosted.Ready((MySqlLigaCupContext)dbContext);
        else if (dbContext is MySqlLigaCupContext)
        {
            // Require the configured schema to exist before the migrator has a chance to create it.
            await dbContext.Database.OpenConnectionAsync();
            await dbContext.Database.MigrateAsync();
        }
        else await MigrateWithSqliteRetryAsync(dbContext, app.Logger);

        app.Logger.LogInformation("LigaCup database ready using {Provider}.", dbContext.Database.ProviderName);
        await using var transaction = await dbContext.BeginWriteAsync();
        await SeedAdminUserAsync(dbContext, app.Configuration, app.Logger);
        await transaction.CommitOwnedAsync();
    }
    catch (Exception exception) when (DatabaseConfiguration.GetProvider(app.Configuration) == DatabaseProvider.MySql)
    {
        var cause = exception.GetBaseException();
        var reason = cause is MySql.Data.MySqlClient.MySqlException sql ? $"MySQL error {sql.Number}" : cause.GetType().Name;
        throw new InvalidOperationException($"MySQL initialization failed ({reason}). Check database identity, TLS, migrations and permissions.");
    }
    catch (Exception exception)
    {
        app.Logger.LogCritical(exception, "LigaCup database initialization failed during startup.");
        throw;
    }
}

static async Task MigrateWithSqliteRetryAsync(LigaCupContext dbContext, ILogger logger)
{
    const int maxAttempts = 6;

    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await dbContext.Database.MigrateAsync();
            return;
        }
        catch (SqliteException exception) when ((exception.SqliteErrorCode is 5 or 6) && attempt < maxAttempts)
        {
            var delay = TimeSpan.FromSeconds(Math.Min(attempt * 5, 20));
            logger.LogWarning(
                exception,
                "SQLite database is temporarily locked during startup. Retrying migration in {DelaySeconds} seconds (attempt {Attempt} of {MaxAttempts}).",
                delay.TotalSeconds,
                attempt + 1,
                maxAttempts);
            await Task.Delay(delay);
        }
    }
}

static async Task SeedAdminUserAsync(LigaCupContext dbContext, IConfiguration configuration, ILogger logger)
{
    var username = configuration["Admin:Username"];
    var password = configuration["Admin:Password"];
    var email = configuration["Admin:Email"];

    if (string.IsNullOrWhiteSpace(username))
    {
        username = "admin";
    }

    // Only ever creates a missing account. An existing password is never reset from configuration.
    if (await dbContext.Users.AnyAsync(user => user.Username == username))
    {
        return;
    }

    if (string.IsNullOrWhiteSpace(password))
    {
        logger.LogWarning("Administrator is missing. Configure Admin:Password to provision it.");
        return;
    }

    dbContext.Users.Add(new User
    {
        Username = username,
        Email = string.IsNullOrWhiteSpace(email) ? null : email,
        PasswordHash = PasswordHasher.Hash(password),
        Role = UserRole.Admin
    });

    await dbContext.SaveChangesAsync();
    logger.LogInformation("Created bootstrap administrator.");
}

public partial class Program { }
