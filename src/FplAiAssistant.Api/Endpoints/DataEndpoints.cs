using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FplAiAssistant.Api.Endpoints;

public static class DataEndpoints
{
    public static RouteGroupBuilder MapDataEndpoints(this RouteGroupBuilder group)
    {
        group.MapPost("/refresh", async (IFplDataService dataService, CancellationToken ct) =>
        {
            var (teams, players) = await dataService.RefreshAsync(ct);
            return Results.Ok(new { teamsWritten = teams, playersWritten = players, refreshedAtUtc = DateTimeOffset.UtcNow });
        })
        .RequireRateLimiting(RateLimitPolicies.DataRefresh)
        .WithName("RefreshData")
        .WithSummary("Pulls the latest player/team data from the official FPL API into the local database.");

        group.MapGet("/status", async (FplDbContext db, CancellationToken ct) =>
        {
            var playerCount = await db.Players.CountAsync(ct);
            var teamCount = await db.Teams.CountAsync(ct);

            // Every row from one refresh shares the same timestamp, so any row tells us when
            // the last refresh happened. (SQLite can't ORDER BY DateTimeOffset server-side.)
            var lastUpdated = playerCount == 0
                ? (DateTimeOffset?)null
                : await db.Players.AsNoTracking().Select(p => p.LastUpdatedUtc).FirstAsync(ct);

            return Results.Ok(new
            {
                playersLoaded = playerCount,
                teamsLoaded = teamCount,
                lastUpdatedUtc = lastUpdated,
            });
        })
        .WithName("GetDataStatus")
        .WithSummary("How many players/teams are loaded locally, and when the data was last refreshed.");

        return group;
    }
}
