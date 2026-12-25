using System.ComponentModel.DataAnnotations;

namespace FplAiAssistant.Api.Models;

/// <summary>
/// Inbound payload for <c>POST /api/advice</c>.
/// Validation attributes are picked up by minimal-API model binding;
/// the endpoint adds its own guard checks for defence-in-depth.
/// </summary>
public record AdviceRequest(
    [Required(AllowEmptyStrings = false, ErrorMessage = "Question must not be empty.")]
    [StringLength(AdviceRequest.MaxQuestionLength, MinimumLength = 1, ErrorMessage = "Question must be between 1 and 500 characters.")]
    string Question
)
{
    /// <summary>
    /// Single source of truth for the question length limit — used by the endpoint,
    /// the Azure OpenAI generator and (mirrored as maxlength) the dashboard input.
    /// </summary>
    public const int MaxQuestionLength = 500;
}

/// <summary>
/// A slim snapshot of one player, passed to the advice generator as grounding context.
/// Keeping it flat (no nested objects) makes it easy to format into a prompt.
/// </summary>
public record PlayerSummary(
    string Name,
    string Team,
    string Position,
    decimal Price,
    int TotalPoints,
    decimal Form,
    decimal SelectedByPercent
);

/// <summary>
/// The full advice response returned by <c>POST /api/advice</c>.
/// <see cref="ConsideredPlayers"/> lets the UI show which players the answer was grounded in,
/// and <see cref="GeneratedBy"/> indicates whether Azure OpenAI or the offline mock answered.
/// </summary>
public record AdviceResponse(
    string Question,
    string Answer,
    IReadOnlyList<PlayerSummary> ConsideredPlayers,
    string GeneratedBy
);
