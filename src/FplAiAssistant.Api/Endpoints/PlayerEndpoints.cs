using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FplAiAssistant.Api.Endpoints;

public static class PlayerEndpoints
{
    private const int DefaultTake = 20;
    private const int MaxTake = 100;

    public static RouteGroupBuilder MapPlayerEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/", async (
            FplDbContext db,
            string? position,
            string? search,
            string? sort,
            int? take,
            int? minPoints,
            decimal? maxPrice,
            CancellationToken ct) =>
        {
            Position? parsedPosition = null;
            if (!string.IsNullOrWhiteSpace(position))
            {
                if (!Enum.TryParse<Position>(position, ignoreCase: true, out var p) || !Enum.IsDefined(p))
                {
                    return Results.BadRequest(new { error = $"Unknown position '{position}'. Use one of: {string.Join(", ", Enum.GetNames<Position>())}." });
                }
                parsedPosition = p;
            }

            var query = db.Players.AsNoTracking();

            if (parsedPosition is not null)
            {
                query = query.Where(p => p.Position == parsedPosition);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                // Case-insensitive name search (SQLite's LIKE is case-insensitive for ASCII).
                var pattern = $"%{search.Trim()}%";
                query = query.Where(p =>
                    EF.Functions.Like(p.WebName, pattern) ||
                    EF.Functions.Like(p.FirstName + " " + p.SecondName, pattern));
            }

            if (minPoints is > 0)
            {
                query = query.Where(p => p.TotalPoints >= minPoints.Value);
            }

            if (maxPrice is > 0)
            {
                query = query.Where(p => p.Price <= maxPrice.Value);
            }

            var effectiveTake = (take is null or <= 0) ? DefaultTake : Math.Min(take.Value, MaxTake);

            // At most ~700 rows survive the filters, so sorting in memory is cheap — and it
            // sidesteps SQLite's limited support for ordering by computed decimal expressions
            // like points-per-million.
            var rows = await query
                .Select(p => new
                {
                    p.Id,
                    p.WebName,
                    Team = p.Team!.ShortName,
                    p.Position,
                    p.Price,
                    p.TotalPoints,
                    p.Form,
                    p.SelectedByPercent,
                })
                .ToListAsync(ct);

            var sorted = (sort ?? "form").ToLowerInvariant() switch
            {
                "points" => rows.OrderByDescending(p => p.TotalPoints),
                "price"  => rows.OrderByDescending(p => p.Price),
                "value"  => rows.OrderByDescending(p => p.Price > 0 ? p.TotalPoints / p.Price : 0),
                "owned"  => rows.OrderByDescending(p => p.SelectedByPercent),
                _        => rows.OrderByDescending(p => p.Form),
            };

            var players = sorted
                .ThenBy(p => p.WebName)
                .Take(effectiveTake)
                .Select(p => new
                {
                    p.Id,
                    p.WebName,
                    p.Team,
                    Position = p.Position.ToString(),
                    p.Price,
                    p.TotalPoints,
                    p.Form,
                    p.SelectedByPercent,
                    PointsPerMillion = p.Price > 0 ? Math.Round(p.TotalPoints / p.Price, 1) : 0m,
                })
                .ToList();

            return Results.Ok(players);
        })
        .WithName("GetPlayers")
        .WithSummary("Lists players. Optional filters: position (Goalkeeper/Defender/Midfielder/Forward), " +
                     "search (name), minPoints, maxPrice; sort = form (default) | points | price | value | owned; take ≤ 100.");

        return group;
    }
}
