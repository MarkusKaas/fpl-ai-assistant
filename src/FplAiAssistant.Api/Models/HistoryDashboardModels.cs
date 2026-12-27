namespace FplAiAssistant.Api.Models;

/// <summary>One gameweek's snapshot in a manager's season-long history.</summary>
/// <param name="Points">Points scored in this single gameweek — what "moves up and down" week to week.</param>
/// <param name="TotalPoints">Cumulative season total after this gameweek.</param>
/// <param name="OverallRank">Overall rank among all FPL managers, if published yet.</param>
/// <param name="TeamValue">Squad value in £m after this gameweek.</param>
/// <param name="Bank">Money in the bank in £m after this gameweek.</param>
/// <param name="TransferCost">Points deducted for extra transfers (hits) this gameweek.</param>
public record GameweekHistoryPoint(
    int Gameweek,
    int Points,
    int TotalPoints,
    int? OverallRank,
    decimal TeamValue,
    decimal Bank,
    int Transfers,
    int TransferCost,
    int PointsOnBench
)
{
    /// <summary>Maps the raw FPL history row (money in tenths of a million) to the API shape.</summary>
    public static GameweekHistoryPoint From(FplGameweekHistoryDto h) => new(
        Gameweek: h.Event,
        Points: h.Points,
        TotalPoints: h.TotalPoints,
        OverallRank: h.OverallRank,
        TeamValue: h.TeamValueTenths / 10m,
        Bank: h.BankTenths / 10m,
        Transfers: h.Transfers,
        TransferCost: h.TransferCost,
        PointsOnBench: h.PointsOnBench);
}

public record TeamHistoryResponse(
    int TeamId,
    string ManagerName,
    string TeamName,
    IReadOnlyList<GameweekHistoryPoint> History
);

/// <summary>One manager's gameweek-by-gameweek series, for the league comparison chart.</summary>
/// <param name="CrestUrl">The manager's favourite club's crest image URL, if they set one — null if not, or unresolved.</param>
public record ManagerGameweekSeries(
    int TeamId,
    string ManagerName,
    string TeamName,
    string? CrestUrl,
    IReadOnlyList<GameweekHistoryPoint> History
);

public record LeagueHistoryResponse(
    int LeagueId,
    string LeagueName,
    IReadOnlyList<ManagerGameweekSeries> Series
);
