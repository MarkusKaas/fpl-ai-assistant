using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Models;
using FplAiAssistant.Api.Services;

namespace FplAiAssistant.Api.Endpoints;

public static class LeagueEndpoints
{
    // Keep this small: a friends' mini-league is a handful of teams, but a big
    // public league could be thousands — and loading a league means one extra
    // HTTP call pair (entry + picks) per team, so this caps the blast radius.
    private const int MaxEntriesToCompare = 30;

    // How many teams are fetched from FPL at once. Firing every team simultaneously
    // (30 teams × 2 calls = 60 parallel requests per page load) is the fastest way to
    // get rate-limited by the FPL API. A handful in flight keeps loads fast but polite.
    private const int MaxConcurrentTeamLoads = 6;

    public static RouteGroupBuilder MapLeagueEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/{leagueId:int}", async (
            int leagueId,
            int? highlightTeamId,
            FplDbContext db,
            IFplLeagueService leagueService,
            IFplTeamService teamService,
            IFplGameweekService gameweekService,
            ILeagueAnalysisService analysisService,
            CancellationToken ct) =>
        {
            var pool = await EndpointHelpers.LoadPlayerPoolAsync(db, ct);
            if (pool.Count == 0)
            {
                return EndpointHelpers.NoPlayerData();
            }

            var standings = await TryLoadStandingsAsync(leagueService, leagueId, ct);
            if (standings is null) return LeagueNotFound(leagueId);

            var loaded = await LoadPerTeamAsync(standings, async (teamId, token) =>
            {
                var info = await teamService.GetEntryInfoAsync(teamId, token);
                var (_, picks) = await teamService.GetCurrentPicksAsync(teamId, token);
                return (Info: info, Picks: (IReadOnlyList<FplPickDto>)picks);
            }, ct);

            var entryInfoByTeam = loaded.ToDictionary(kv => kv.Key, kv => kv.Value.Info);
            var picksByTeam = loaded.ToDictionary(kv => kv.Key, kv => kv.Value.Picks);

            var asOfGameweek = await gameweekService.GetCurrentSquadGameweekAsync(ct);

            var dashboard = analysisService.BuildLeagueDashboard(
                standings, entryInfoByTeam, picksByTeam, pool, asOfGameweek, highlightTeamId);

            return Results.Ok(dashboard);
        })
        .WithName("GetLeagueDashboard")
        .WithSummary("Loads a classic FPL league's standings and compares squad value, bank, gameweek points and captain choice across managers.");

        group.MapGet("/{leagueId:int}/history", async (
            int leagueId,
            IFplLeagueService leagueService,
            IFplTeamService teamService,
            IFplGameweekService gameweekService,
            ILeagueAnalysisService analysisService,
            CancellationToken ct) =>
        {
            var standings = await TryLoadStandingsAsync(leagueService, leagueId, ct);
            if (standings is null) return LeagueNotFound(leagueId);

            var loaded = await LoadPerTeamAsync(standings, async (teamId, token) =>
            {
                var info = await teamService.GetEntryInfoAsync(teamId, token);
                var history = await teamService.GetHistoryAsync(teamId, token);
                return (Info: info, History: history);
            }, ct);

            var entryInfoByTeam = loaded.ToDictionary(kv => kv.Key, kv => kv.Value.Info);
            var historyByTeam = loaded.ToDictionary(kv => kv.Key, kv => kv.Value.History);

            var crestUrlsByTeamId = await gameweekService.GetTeamCrestUrlsAsync(ct);

            var response = analysisService.BuildLeagueHistory(standings, entryInfoByTeam, historyByTeam, crestUrlsByTeamId);
            return Results.Ok(response);
        })
        .WithName("GetLeagueHistory")
        .WithSummary("Loads gameweek-by-gameweek points for every manager in a classic league, for a season-long comparison chart.");

        return group;
    }

    private static async Task<FplLeagueStandingsDto?> TryLoadStandingsAsync(
        IFplLeagueService leagueService, int leagueId, CancellationToken ct)
    {
        try
        {
            return await leagueService.GetClassicLeagueStandingsAsync(leagueId, ct);
        }
        catch (Exception ex) when (EndpointHelpers.IsFplLoadFailure(ex))
        {
            return null;
        }
    }

    private static IResult LeagueNotFound(int leagueId) => Results.NotFound(new
    {
        error = $"Couldn't load FPL league {leagueId}. Double-check the league ID from your league's URL " +
                "(fantasy.premierleague.com/leagues/<id>/standings/c).",
    });

    /// <summary>
    /// Runs <paramref name="loadTeam"/> for the top league entries with bounded concurrency.
    /// A single team failing (private profile, transient error, timeout) is skipped so it
    /// just doesn't appear in the comparison, rather than failing the whole league.
    /// </summary>
    private static async Task<IReadOnlyDictionary<int, T>> LoadPerTeamAsync<T>(
        FplLeagueStandingsDto standings,
        Func<int, CancellationToken, Task<T>> loadTeam,
        CancellationToken ct)
    {
        var teamIds = standings.Standings.Results
            .Take(MaxEntriesToCompare)
            .Select(r => r.Entry)
            .Distinct()
            .ToList();

        using var throttle = new SemaphoreSlim(MaxConcurrentTeamLoads);

        var tasks = teamIds.Select(async teamId =>
        {
            await throttle.WaitAsync(ct);
            try
            {
                return (TeamId: teamId, Ok: true, Value: await loadTeam(teamId, ct));
            }
            // A per-team HttpClient timeout surfaces as TaskCanceledException; skip that team,
            // but let a genuine client cancellation (ct) propagate and end the request.
            catch (Exception ex) when (EndpointHelpers.IsFplLoadFailure(ex) || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                return (TeamId: teamId, Ok: false, Value: default(T)!);
            }
            finally
            {
                throttle.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        return results.Where(r => r.Ok).ToDictionary(r => r.TeamId, r => r.Value);
    }
}
