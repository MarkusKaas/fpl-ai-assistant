using System.Text;
using FplAiAssistant.Api.Models;

namespace FplAiAssistant.Api.Services;

/// <summary>
/// Deterministic, zero-cost stand-in for <see cref="AzureOpenAiAdviceGenerator"/>.
/// Registered automatically whenever Azure OpenAI isn't configured, so the app
/// (and its GitHub Actions build) always runs end-to-end without needing a paid
/// API key — useful for demos, CI, and anyone cloning the repo to try it out.
///
/// Responses are keyword-aware: the generator reads the question and picks a
/// framing (captain, transfer, budget, differential, or generic) so the offline
/// answer at least sounds relevant to what was asked.
/// </summary>
public class MockAdviceGenerator : IAdviceGenerator
{
    public string Name => "offline-mock";

    public Task<string> GenerateAsync(string question, IReadOnlyList<PlayerSummary> context, CancellationToken cancellationToken = default)
    {
        if (context.Count == 0)
        {
            return Task.FromResult(
                "[offline mode] No players matched that question closely enough to give a grounded answer. " +
                "Try naming a position (GK, Defender, Midfielder, Forward), or run POST /api/data/refresh if the database is empty.");
        }

        var q = question.ToLowerInvariant();
        var top = context[0];
        var others = context.Skip(1).Take(3).Select(p => p.Name).ToList();
        var othersPhrase = others.Count > 0 ? $" Alternatives: {string.Join(", ", others)}." : string.Empty;

        var body = DetectIntent(q) switch
        {
            Intent.Captain =>
                $"For the captain armband, {top.Name} ({top.Team}) looks the best pick in this dataset — " +
                $"form {top.Form} and {top.TotalPoints} pts this season at £{top.Price}m." + othersPhrase,

            Intent.Transfer =>
                $"If you're looking for a transfer target, {top.Name} ({top.Team}, {top.Position}) stands out: " +
                $"£{top.Price}m, form {top.Form}, {top.TotalPoints} pts this season." + othersPhrase,

            Intent.Budget =>
                $"On a budget, {top.Name} ({top.Team}, {top.Position}) offers strong value at £{top.Price}m — " +
                $"{top.TotalPoints} pts this season with a form of {top.Form}." + othersPhrase,

            Intent.Differential =>
                $"{top.Name} ({top.Team}, {top.Position}) is owned by only {top.SelectedByPercent}% of managers — " +
                $"a genuine differential with {top.TotalPoints} pts and form {top.Form}." + othersPhrase,

            _ =>
                $"Based on form and points, {top.Name} ({top.Team}, {top.Position}) is the strongest match: " +
                $"£{top.Price}m, {top.TotalPoints} pts this season, form {top.Form}." + othersPhrase,
        };

        return Task.FromResult($"[offline mode — configure AzureOpenAI in appsettings for natural-language answers] {body}");
    }

    private static Intent DetectIntent(string q)
    {
        if (q.Contains("captain") || q.Contains("armband") || q.Contains("vc ") || q.Contains("vice captain"))
            return Intent.Captain;
        if (q.Contains("transfer") || q.Contains("bring in") || q.Contains("buy") || q.Contains("sign"))
            return Intent.Transfer;
        if (q.Contains("budget") || q.Contains("cheap") || q.Contains("affordable") || q.Contains("under £"))
            return Intent.Budget;
        if (q.Contains("differential") || q.Contains("low ownership") || q.Contains("hidden gem") || q.Contains("unique"))
            return Intent.Differential;
        return Intent.Generic;
    }

    private enum Intent { Captain, Transfer, Budget, Differential, Generic }
}
