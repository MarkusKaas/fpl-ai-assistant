namespace FplAiAssistant.Api;

/// <summary>
/// Centralises the base URL, endpoint templates, and shared HTTP client configuration
/// for the official, public Fantasy Premier League API. Keeping these in one place
/// means a URL change or a User-Agent update is a one-line edit rather than a grep.
/// </summary>
public static class FplApiConstants
{
    private const string Base = "https://fantasy.premierleague.com/api";

    // ── Static endpoints ────────────────────────────────────────────────────────

    /// <summary>
    /// Bootstrap: teams, players, events, and the current gameweek.
    /// Expensive — ~1 MB of JSON. Cache the response rather than polling it.
    /// </summary>
    public const string BootstrapStatic = $"{Base}/bootstrap-static/";

    /// <summary>All fixtures for the current season.</summary>
    public const string Fixtures = $"{Base}/fixtures/";

    /// <summary>Fixtures that have not yet been played (<c>?future=1</c>).</summary>
    public const string FixturesFuture = $"{Base}/fixtures/?future=1";

    // ── Parameterised endpoint templates (use string.Format / interpolation) ───

    /// <summary>
    /// Manager profile — squad value, bank, league memberships.
    /// <c>{0}</c> = teamId (int).
    /// </summary>
    public const string EntryInfo = $"{Base}/entry/{{0}}/";

    /// <summary>
    /// A manager's squad picks for a specific gameweek.
    /// <c>{0}</c> = teamId (int), <c>{1}</c> = gameweek number (int).
    /// </summary>
    public const string EntryPicks = $"{Base}/entry/{{0}}/event/{{1}}/picks/";

    /// <summary>
    /// A manager's full season history (one row per completed gameweek).
    /// <c>{0}</c> = teamId (int).
    /// </summary>
    public const string EntryHistory = $"{Base}/entry/{{0}}/history/";

    /// <summary>
    /// Classic-league standings (first page).
    /// <c>{0}</c> = leagueId (int).
    /// </summary>
    public const string ClassicLeagueStandings = $"{Base}/leagues-classic/{{0}}/standings/";

    // ── Shared HTTP client configuration ─────────────────────────────────────

    /// <summary>
    /// The User-Agent header sent with every request to the FPL API.
    /// The FPL API is public and unauthenticated, but a descriptive User-Agent
    /// is good practice and helps the FPL team identify client traffic.
    /// </summary>
    public const string UserAgent = "FplAiAssistant/1.0 (portfolio project)";

    /// <summary>
    /// Default HTTP timeout for FPL API calls. 30 s is generous for the bootstrap
    /// endpoint (~1 MB) and well within what the FPL servers respond to.
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Sliding TTL used by services that cache FPL API responses in memory.
    /// 15 minutes gives reasonably fresh data without hammering the API.
    /// </summary>
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);
}
