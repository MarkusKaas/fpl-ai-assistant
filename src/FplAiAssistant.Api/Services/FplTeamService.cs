using System.Net.Http.Json;
using FplAiAssistant.Api.Models;
using Microsoft.Extensions.Caching.Memory;

namespace FplAiAssistant.Api.Services;

/// <summary>
/// Reads a manager's team data from the official, public FPL API — the same
/// data shown on a manager's public profile page, no login or API key needed:
///   GET https://fantasy.premierleague.com/api/entry/{teamId}/
///   GET https://fantasy.premierleague.com/api/entry/{teamId}/event/{eventId}/picks/
///   GET https://fantasy.premierleague.com/api/entry/{teamId}/history/
///
/// Entry info (manager name, squad value, bank) is cached for
/// <see cref="FplApiConstants.CacheTtl"/> to avoid redundant round-trips when
/// comparing a league of 30 managers — without caching every league load would
/// fire 30 identical profile fetches.
/// </summary>
public class FplTeamService : IFplTeamService
{
    private readonly HttpClient _httpClient;
    private readonly IFplGameweekService _gameweekService;
    private readonly IMemoryCache _cache;

    public FplTeamService(HttpClient httpClient, IFplGameweekService gameweekService, IMemoryCache cache)
    {
        _httpClient = httpClient;
        _gameweekService = gameweekService;
        _cache = cache;
    }

    public async Task<FplEntryInfoDto> GetEntryInfoAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"entry_info_{teamId}";

        if (_cache.TryGetValue(cacheKey, out FplEntryInfoDto? cached) && cached is not null)
            return cached;

        var info = await _httpClient.GetFromJsonAsync<FplEntryInfoDto>(
            string.Format(FplApiConstants.EntryInfo, teamId), cancellationToken)
            ?? throw new InvalidOperationException($"FPL team {teamId} was not found.");

        _cache.Set(cacheKey, info, FplApiConstants.CacheTtl);
        return info;
    }

    public async Task<(int Gameweek, List<FplPickDto> Picks)> GetCurrentPicksAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var gameweek = await _gameweekService.GetCurrentSquadGameweekAsync(cancellationToken);

        var response = await _httpClient.GetFromJsonAsync<FplPicksResponseDto>(
            string.Format(FplApiConstants.EntryPicks, teamId, gameweek), cancellationToken)
            ?? throw new InvalidOperationException($"No picks found for FPL team {teamId} in gameweek {gameweek}.");

        return (gameweek, response.Picks);
    }

    public async Task<IReadOnlyList<FplGameweekHistoryDto>> GetHistoryAsync(int teamId, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<FplEntryHistoryDto>(
            string.Format(FplApiConstants.EntryHistory, teamId), cancellationToken)
            ?? throw new InvalidOperationException($"No history found for FPL team {teamId}.");

        return response.Current;
    }
}
