using System.Text.Json;
using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FplAiAssistant.Api.Endpoints;

/// <summary>
/// Small pieces shared by several endpoint groups. Before this existed, the
/// "no player data" response and the FPL-failure exception filter were
/// copy-pasted into four handlers, and had already started to drift.
/// </summary>
internal static class EndpointHelpers
{
    /// <summary>
    /// Loads the full local player pool (~700 players) with each player's club,
    /// for read-only analysis. No change tracking, but with identity resolution
    /// so all players of one club share a single <see cref="Team"/> instance.
    /// </summary>
    public static Task<List<Player>> LoadPlayerPoolAsync(FplDbContext db, CancellationToken ct) =>
        db.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Team)
            .ToListAsync(ct);

    /// <summary>409 returned while the local database hasn't been populated yet.</summary>
    public static IResult NoPlayerData() => Results.Conflict(new
    {
        error = "No player data loaded yet. Click \"Refresh player data\" (POST /api/data/refresh) first.",
    });

    /// <summary>
    /// True for the exceptions an FPL API call throws when the requested team or
    /// league doesn't exist, is private, or returned unexpected JSON — i.e. the
    /// cases that should become a friendly 404 rather than a 5xx.
    /// </summary>
    public static bool IsFplLoadFailure(Exception ex) =>
        ex is HttpRequestException or InvalidOperationException or JsonException;
}
