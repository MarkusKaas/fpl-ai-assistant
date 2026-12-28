using System.Text.Json;
using System.Threading.RateLimiting;
using FplAiAssistant.Api;
using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Endpoints;
using FplAiAssistant.Api.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// --- Database (SQLite — zero setup, fine for a single-instance MVP) ---
var connectionString = builder.Configuration.GetConnectionString("Default") ?? "Data Source=fplai.db";
builder.Services.AddDbContext<FplDbContext>(options => options.UseSqlite(connectionString));

builder.Services.AddMemoryCache();

// --- Shared FPL API client configuration ---
// All typed HttpClients that call the public FPL API use the same User-Agent and
// timeout. A local function means one edit propagates to every registration.
void ConfigureFplClient(HttpClient client)
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd(FplApiConstants.UserAgent);
    client.Timeout = FplApiConstants.DefaultTimeout;
}

// --- Data ingestion (bootstrap-static → SQLite) ---
builder.Services.AddHttpClient<IFplDataService, FplDataService>(ConfigureFplClient);

// --- Team dashboard: a manager's live squad, next-fixture difficulty, and
//     transfer/captain suggestions (entry, picks and fixtures endpoints). ---
builder.Services.AddHttpClient<IFplGameweekService, FplGameweekService>(ConfigureFplClient);
builder.Services.AddHttpClient<IFplFixtureService, FplFixtureService>(ConfigureFplClient);
builder.Services.AddHttpClient<IFplTeamService, FplTeamService>(ConfigureFplClient);

// --- League comparison: standings for a classic mini-league plus the same
//     squad-value/bank/captain signals as the single-team dashboard. ---
builder.Services.AddHttpClient<IFplLeagueService, FplLeagueService>(ConfigureFplClient);

// --- Pure-logic services (no external dependencies, unit-tested) ---
builder.Services.AddScoped<IPlayerRetrievalService, PlayerRetrievalService>();
builder.Services.AddScoped<ISquadAnalysisService, SquadAnalysisService>();
builder.Services.AddScoped<ILeagueAnalysisService, LeagueAnalysisService>();

// --- Advice generation: use Azure OpenAI only if it's actually configured,
//     otherwise fall back to the free offline generator. This means the app
//     (and CI) always runs end-to-end with zero setup, and upgrades to real
//     AI-generated answers the moment credentials are supplied. ---
var azureOpenAiConfigured =
    !string.IsNullOrWhiteSpace(builder.Configuration["AzureOpenAI:Endpoint"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["AzureOpenAI:ApiKey"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["AzureOpenAI:DeploymentName"]);

if (azureOpenAiConfigured)
{
    builder.Services.AddSingleton<IAdviceGenerator, AzureOpenAiAdviceGenerator>();
}
else
{
    builder.Services.AddSingleton<IAdviceGenerator, MockAdviceGenerator>();
}

// --- Rate limiting. A single league load fans out to ~60 FPL API calls, so an
//     unthrottled client (or a double-clicking user) could get this server's IP
//     throttled by FPL for everyone. Limits are per client IP and configurable. ---
var upstreamPermitsPerMinute = builder.Configuration.GetValue("RateLimiting:UpstreamPermitsPerMinute", 30);
var refreshPermitsPerMinute = builder.Configuration.GetValue("RateLimiting:RefreshPermitsPerMinute", 3);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(RateLimitPolicies.FplUpstream, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = upstreamPermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));

    options.AddPolicy(RateLimitPolicies.DataRefresh, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = refreshPermitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));

    // Match the { error } shape the dashboard already reads from every other failure.
    options.OnRejected = async (context, ct) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
        }
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { error = "Too many requests — please wait a minute and try again." }, ct);
    };
});

// --- Compress JSON and static assets. app.js alone is ~30 KB and the league
//     endpoints return sizeable JSON; Brotli/Gzip cut that by 70-80%. ---
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

// --- Global error handling. Without this, an FPL outage during e.g. POST /api/data/refresh
//     surfaced as a bare 500 with no body, and the dashboard could only say "Refresh failed (500)".
//     Upstream failures now map to 502/504 with a readable { error } plus RFC 7807 fields. ---
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("UnhandledException");

    var (status, message) = exception switch
    {
        // HttpClient.Timeout surfaces as TaskCanceledException wrapping a TimeoutException.
        TaskCanceledException { InnerException: TimeoutException } =>
            (StatusCodes.Status504GatewayTimeout, "The FPL API took too long to respond. Try again shortly."),
        // The browser went away mid-request — not a server fault, don't log it as one.
        OperationCanceledException when context.RequestAborted.IsCancellationRequested =>
            (StatusCodes.Status499ClientClosedRequest, "Request was cancelled."),
        HttpRequestException or JsonException =>
            (StatusCodes.Status502BadGateway, "The FPL API is unavailable or returned unexpected data. Try again shortly."),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong on our side."),
    };

    if (status == StatusCodes.Status499ClientClosedRequest)
    {
        context.Response.StatusCode = status;
        return;
    }

    if (status == StatusCodes.Status500InternalServerError)
        logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
    else
        logger.LogWarning(exception, "Upstream failure for {Method} {Path}", context.Request.Method, context.Request.Path);

    await Results.Problem(
            title: message,
            statusCode: status,
            extensions: new Dictionary<string, object?> { ["error"] = message })
        .ExecuteAsync(context);
}));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// --- Baseline security headers for the dashboard and API responses. ---
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["X-Frame-Options"] = "DENY";
    await next();
});

app.UseResponseCompression();

// --- Web dashboard (wwwroot/index.html + app.js) — a small static UI on top
//     of the API below. No build step: plain HTML/CSS/JS, fetch()ed straight
//     from the endpoints this file maps. ---
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRateLimiter();

app.MapGet("/api/health", async (FplDbContext db, CancellationToken ct) =>
{
    var databaseReachable = await db.Database.CanConnectAsync(ct);
    var playersLoaded = databaseReachable && await db.Players.AnyAsync(ct);

    var body = new
    {
        status = databaseReachable ? "ok" : "degraded",
        adviceGenerator = azureOpenAiConfigured ? "azure-openai" : "offline-mock",
        database = databaseReachable ? "reachable" : "unreachable",
        playerDataLoaded = playersLoaded,
    };
    return databaseReachable ? Results.Ok(body) : Results.Json(body, statusCode: StatusCodes.Status503ServiceUnavailable);
})
.WithName("Health");

app.MapGroup("/api/data").MapDataEndpoints();
app.MapGroup("/api/players").MapPlayerEndpoints();
app.MapGroup("/api/advice").MapAdviceEndpoints();
app.MapGroup("/api/team").MapTeamEndpoints().RequireRateLimiting(RateLimitPolicies.FplUpstream);
app.MapGroup("/api/league").MapLeagueEndpoints().RequireRateLimiting(RateLimitPolicies.FplUpstream);

// Ensure the SQLite schema exists. A real production app would use EF Core
// migrations (`dotnet ef migrations add ...`) instead — EnsureCreated is the
// pragmatic choice for a single-file MVP database with no schema history to manage yet.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FplDbContext>();
    db.Database.EnsureCreated();
}

app.Run();

/// <summary>Named rate-limiter policies, shared between registration and endpoint mapping.</summary>
internal static class RateLimitPolicies
{
    public const string FplUpstream = "fpl-upstream";
    public const string DataRefresh = "data-refresh";
}

// Exposed for WebApplicationFactory-based integration tests.
public partial class Program { }
