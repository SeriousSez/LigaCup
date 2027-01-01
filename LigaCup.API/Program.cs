using System.Text;
using System.Reflection;
using System.Text.Json.Serialization;
using LigaCup.API;
using LigaCup.API.Endpoints;
using LigaCup.API.Hubs;
using LigaCup.API.Payments;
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

builder.Services.AddSingleton(TimeProvider.System);
var accounts = AccountLaunch.From(builder.Environment, builder.Configuration, releaseId);
builder.Services.AddSingleton(accounts);
if (accounts.Staging) builder.Services.AddSingleton<StagingCapture>();
var registrationLaunch = RegistrationLaunch.From(builder.Environment, builder.Configuration, releaseId);
builder.Services.AddSingleton(registrationLaunch);
builder.AddPayments();
builder.Services.AddRegistrationLimits();
builder.Services.AddSingleton(new PublicWebsite(builder.Configuration.GetValue("Website:OrganizationId", 1)));
builder.Services.AddSingleton(sp => new OrganizerPolicy(sp.GetRequiredService<PublicWebsite>()));
builder.Services.AddSingleton(StagingMailPolicy.Load(builder.Environment, accounts, builder.Configuration, releaseId));
builder.Services.AddSingleton<IAccountSmtp, AccountSmtp>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<MailProofs>();
builder.Services.AddScoped<MailEvents>();
builder.Services.AddScoped<Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor>(sp => sp.GetRequiredService<MailEvents>());
builder.Services.AddScoped<MailWorker>();
builder.Services.AddScoped<MailRenderer>();
builder.Services.AddSingleton<NotificationJobs>();
builder.Services.AddHostedService<NotificationPump>();
builder.Services.AddSingleton<NewRegistrationReference>(RegistrationReference.Create);
builder.Services.AddSingleton<NewEnquiryReference>(RegistrationReference.CreateEnquiry);
builder.Services.AddSingleton<AccountConnections>();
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

builder.Services.AddAuthentication().AddCookie(TournamentMedia.Scheme, options => {
    options.Cookie.Name = "LigaCup.WorkspaceImages";
    options.Cookie.Path = "/uploads/rules";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(10);
    options.SlidingExpiration = false;
});
builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200"];

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (builder.Environment.IsDevelopment())
    {
        policy.SetIsOriginAllowed(origin =>
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps && uri.IsLoopback && allowedOrigins.Contains(origin)) &&
            (uri.Port == 4200 || (uri.IsLoopback && (builder.Configuration.GetValue<bool>("ReviewMedia:SyntheticLocalReview") || builder.Configuration.GetValue<bool>("ReviewMedia:PrivateLocalReview")) && allowedOrigins.Contains(origin))));
    }
    else
    {
        policy.WithOrigins(allowedOrigins);
    }

    policy.AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials();
}));

var privateLocalReview = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("ReviewMedia:PrivateLocalReview");
if (privateLocalReview && (builder.Configuration["urls"]?.Split(';') is not { Length: > 0 } bindings ||
    bindings.Any(binding => !Uri.TryCreate(binding, UriKind.Absolute, out var address) || !address.IsLoopback)))
    throw new InvalidOperationException("Private local review requires explicit loopback-only bindings.");
var localReview = builder.Environment.IsDevelopment() && (privateLocalReview || builder.Configuration.GetValue<bool>("ReviewMedia:SyntheticLocalReview"));
if (localReview && (!Uri.TryCreate(allowedOrigins.FirstOrDefault(), UriKind.Absolute, out var reviewOrigin) || !reviewOrigin.IsLoopback))
    throw new InvalidOperationException("Synthetic review requires a loopback client.");
if (localReview) builder.Configuration["Release:Id"] = "local-synthetic";
if (builder.Environment.IsStaging() || localReview) builder.Services.AddStagingAccess();
var app = builder.Build();

app.UseRequestErrors();
app.UseCors();
if (app.Environment.IsStaging()) app.UseStagingAccess(app.Configuration, requiredApiHost: hosted!.ApiHost);
else if (localReview) app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api/review-media") || ctx.Request.Path == "/staging-access",
    branch => branch.UseStagingAccess(app.Configuration, allowedOrigins[0]));
if (hosted != null)
{
    var contract = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a => a.Key == "LigaCupContract")?.Value;
    if (app.Environment.IsStaging() && contract?.Length != 64)
        throw new InvalidOperationException("Missing browser contract.");
    app.Use(async (context, next) =>
    {
        // A tab can outlive a coordinated cutover, even after another tab signs in.
        // This is a compatibility check, independent of authentication and authorization.
        var client = context.Request.Headers["X-LigaCup-Contract"].ToString();
        if (context.Request.Path.StartsWithSegments("/hubs"))
            client = context.Request.Query["contract"].ToString();
        if (client.Length > 0 && client != contract)
        {
            context.Response.StatusCode = StatusCodes.Status412PreconditionFailed;
            return;
        }
        if (context.Request.Path == "/api/ready" && contract != null)
            ReadinessHeaders.Set(context.Response, contract);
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
app.Use(async (http, next) => {
    if (http.Request.Path.StartsWithSegments("/api/payments") || http.Request.Path.StartsWithSegments("/api/admin/payments")
        || http.Request.Path.StartsWithSegments("/api/admin/organization/notifications")
        || http.Request.Path.StartsWithSegments("/api/admin/platform/notifications")
        || http.Request.Path.StartsWithSegments("/api/account") || http.Request.Path.StartsWithSegments("/api/auth")
        || http.Request.Path.StartsWithSegments("/api/place-offers") || http.Request.Path.StartsWithSegments("/uploads") || http.Request.Path.StartsWithSegments("/api/listings")
        || http.Request.Path.StartsWithSegments("/api/contact") || http.Request.Path.StartsWithSegments("/api/tournaments"))
        http.Response.Headers.CacheControl = "private, no-store";
    await next();
});
app.MapTournamentMedia();
if (app.Environment.IsStaging() || localReview) app.MapReviewMedia(app.Configuration["ReviewMedia:Root"]);
app.UseRateLimiter();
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
app.MapAppearance();
if (app.Environment.IsStaging()) app.MapStagingClientCheck();
app.MapAccounts();
app.MapDuties();
app.MapNotifications();
app.MapTournamentEndpoints();
app.MapCommercialEndpoints();
app.MapEnquiries();
app.MapRegistrationEndpoints();
app.MapPayments();
app.MapOrganizerEndpoints();
app.MapLiveEndpoints();
app.MapUserEndpoints();
app.MapOrganizationEndpoints();
app.MapWebsiteUsers();
app.MapHub<LiveHub>("/hubs/live", options => options.CloseOnAuthenticationExpiration = true);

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
        await scope.ServiceProvider.GetRequiredService<PaymentPolicy>().ValidateStore(dbContext);
        await InitialAccount.CreateAsync(dbContext, app.Configuration["Admin:Username"], app.Configuration["Admin:Password"],
            app.Configuration["Admin:Email"], app.Logger);
        await OrganizationBootstrap.AssignAsync(dbContext, app.Configuration["Bootstrap:OwnerUserId"],
            app.Configuration["Bootstrap:PlatformAdminUserId"], app.Logger);
        await transaction.CommitOwnedAsync();
    }
    catch (Exception exception) when (DatabaseConfiguration.GetProvider(app.Configuration) == DatabaseProvider.MySql)
    {
        var cause = exception.GetBaseException();
        var reason = cause is MySql.Data.MySqlClient.MySqlException sql ? $"MySQL error {sql.Number}" : cause.GetType().Name;
        if (app.Environment.IsEnvironment("Testing"))
        {
            // Method names distinguish provider, migration and bootstrap failures without emitting connection details.
            var frames = new System.Diagnostics.StackTrace(cause).GetFrames().Take(8)
                .Select(frame => frame.GetMethod()).Where(method => method != null)
                .Select(method => method!.DeclaringType?.FullName + "." + method.Name);
            reason += " at " + string.Join(" > ", frames);
        }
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

public partial class Program { }
