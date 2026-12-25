namespace FplAiAssistant.Api;

/// <summary>
/// The Fantasy Premier League game rules this app's suggestions must respect.
/// Kept in one place so the analysis services and their tests agree on them.
/// </summary>
public static class FplRules
{
    /// <summary>A squad may contain at most three players from any one Premier League club.</summary>
    public const int MaxPlayersPerClub = 3;

    /// <summary>A full FPL squad: 2 GK, 5 DEF, 5 MID, 3 FWD.</summary>
    public const int SquadSize = 15;

    /// <summary>Squad positions 1–11 are the starting XI; 12–15 are the bench, in order.</summary>
    public const int StartingXiSize = 11;

    /// <summary>
    /// The 8 (Def, Mid, Fwd) shapes that are legal for an FPL starting XI
    /// (plus 1 goalkeeper = 11 players).
    /// </summary>
    public static readonly IReadOnlyList<(int Def, int Mid, int Fwd)> ValidFormations =
    [
        (3, 4, 3), (3, 5, 2), (4, 3, 3), (4, 4, 2), (4, 5, 1), (5, 2, 3), (5, 3, 2), (5, 4, 1),
    ];
}
