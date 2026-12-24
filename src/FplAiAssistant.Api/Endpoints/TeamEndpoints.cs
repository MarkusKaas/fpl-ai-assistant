using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Models;
using FplAiAssistant.Api.Services;

namespace FplAiAssistant.Api.Endpoints;

public static class TeamEndpoints
{
    /// <summary>How many upcoming fixtures feed the fixture-difficulty score.</summary>
    private const int FixtureLookahead = 3;

    public static RouteGroupBuilder MapTeamEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/{teamId:int}", async (
            int teamId,
            FplDbContext db,
            IFplTeamService teamService,
            IFplFixtureService fixtureService,
            IFplGameweekService gameweekService,
            ISquadAnalysisService analysisService,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var pool = await EndpointHelpers.LoadPlayerPoolAsync(db, ct);
            if (pool.Count == 0)
            {
                return EndpointHelpers.NoPlayerData();
            }

            FplEntryInfoDto entryInfo;
            int gameweek;
            List<FplPickDto> picks;
            try
            {
                entryInfo = await teamService.GetEntryInfoAsync(teamId, ct);
                (gameweek, picks) = await teamService.GetCurrentPicksAsync(teamId, ct);
            }
            catch (Exception ex) when (EndpointHelpers.IsFplLoadFailure(ex))
            {
                return Results.NotFound(new
                {
                    error = $"Couldn't load FPL team {teamId}. Double-check the team ID from your FPL team URL " +
                            "(fantasy.premierleague.com/entry/<id>/...).",
                });
            }

            var nextGameweek = await gameweekService.GetNextGameweekAsync(ct);
            var fixturesByTeam = await fixtureService.GetUpcomingFixturesByTeamAsync(nextGameweek, count: FixtureLookahead, cancellationToken: ct);

            var pickIds = new HashSet<int>(picks.Select(pick => pick.Element));
            var squadPlayers = pool.Where(p => pickIds.Contains(p.Id)).ToList();

            if (squadPlayers.Count < pickIds.Count)
            {
                // A new signing the local DB doesn't know about yet — the dashboard still
                // renders, just without that player; a data refresh fixes it.
                loggerFactory.CreateLogger("TeamDashboard").LogInformation(
                    "{Missing} of team {TeamId}'s picks aren't in the local player data; a refresh may be needed",
                    pickIds.Count - squadPlayers.Count, teamId);
            }

            var dashboard = analysisService.BuildDashboard(entryInfo, gameweek, picks, squadPlayers, pool, fixturesByTeam);

            return Results.Ok(dashboard);
        })
        .WithName("GetTeamDashboard")
        .WithSummary("Loads a manager's current squad by public FPL team ID, enriches it with next-3-fixture difficulty, and suggests a captain and transfers.");

        group.MapGet("/{teamId:int}/history", async (
            int teamId,
            IFplTeamService teamService,
            CancellationToken ct) =>
        {
            FplEntryInfoDto entryInfo;
            IReadOnlyList<FplGameweekHistoryDto> history;
            try
            {
                entryInfo = await teamService.GetEntryInfoAsync(teamId, ct);
                history = await teamService.GetHistoryAsync(teamId, ct);
            }
            catch (Exception ex) when (EndpointHelpers.IsFplLoadFailure(ex))
            {
                return Results.NotFound(new
                {
                    error = $"Couldn't load history for FPL team {teamId}. Double-check the team ID from your FPL team URL.",
                });
            }

            var points = history
                .OrderBy(h => h.Event)
                .Select(GameweekHistoryPoint.From)
                .ToList();

            return Results.Ok(new TeamHistoryResponse(
                TeamId: entryInfo.Id,
                ManagerName: $"{entryInfo.PlayerFirstName} {entryInfo.PlayerLastName}".Trim(),
                TeamName: entryInfo.Name,
                History: points));
        })
        .WithName("GetTeamHistory")
        .WithSummary("Loads a manager's season-long, gameweek-by-gameweek points and overall-rank history.");

        return group;
    }
}
