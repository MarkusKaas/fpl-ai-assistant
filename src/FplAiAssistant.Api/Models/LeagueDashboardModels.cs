namespace FplAiAssistant.Api.Models;

/// <summary>
/// One manager's row in a league comparison — standings plus the same
/// squad-value/bank/captain signals shown on the single-team dashboard, so
/// friends in a mini-league can see not just who's ahead but why.
/// </summary>
/// <param name="RankChange">Positive = moved up the league since last gameweek, negative = dropped, 0 = no data / unchanged.</param>
/// <param name="PointsBehindLeader">Total points behind first place (0 for the leader).</param>
/// <param name="CaptainName">This gameweek's captain, or null if the picks couldn't be loaded.</param>
public record LeagueEntryView(
    int TeamId,
    string ManagerName,
    string TeamName,
    int Rank,
    int RankChange,
    int Total,
    int PointsBehindLeader,
    int GameweekPoints,
    decimal TeamValue,
    decimal Bank,
    string? CaptainName
);

/// <param name="ViewerTeamId">The team ID the caller asked to highlight as "you", if any — echoed back for the UI.</param>
/// <param name="AverageGameweekPoints">Mean gameweek score across the compared managers, for context next to each row.</param>
/// <param name="MostCaptained">The most popular captain in the league this gameweek, with how many managers chose him.</param>
public record LeagueDashboardResponse(
    int LeagueId,
    string LeagueName,
    int AsOfGameweek,
    int? ViewerTeamId,
    IReadOnlyList<LeagueEntryView> Entries,
    LeagueEntryView? TopGameweekScorer,
    LeagueEntryView? MostValuableSquad,
    LeagueEntryView? BiggestClimber,
    decimal AverageGameweekPoints,
    CaptainPick? MostCaptained
);

/// <summary>A captain choice and how many managers in the league made it.</summary>
public record CaptainPick(string Name, int Count);
