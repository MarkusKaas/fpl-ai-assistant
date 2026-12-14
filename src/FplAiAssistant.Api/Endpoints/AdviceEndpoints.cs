using FplAiAssistant.Api.Data;
using FplAiAssistant.Api.Models;
using FplAiAssistant.Api.Services;

namespace FplAiAssistant.Api.Endpoints;

public static class AdviceEndpoints
{
    public static RouteGroupBuilder MapAdviceEndpoints(this RouteGroupBuilder group)
    {
        group.MapPost("/", async (
            AdviceRequest request,
            FplDbContext db,
            IPlayerRetrievalService retrieval,
            IAdviceGenerator generator,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var question = request.Question?.Trim() ?? string.Empty;

            if (question.Length == 0)
                return Results.BadRequest(new { error = "Question must not be empty." });

            if (question.Length > AdviceRequest.MaxQuestionLength)
                return Results.BadRequest(new { error = $"Question must be {AdviceRequest.MaxQuestionLength} characters or fewer." });

            var pool = await EndpointHelpers.LoadPlayerPoolAsync(db, ct);
            if (pool.Count == 0)
            {
                return EndpointHelpers.NoPlayerData();
            }

            var context = retrieval.Retrieve(question, pool);
            var answer = await generator.GenerateAsync(question, context, ct);

            loggerFactory.CreateLogger("Advice").LogInformation(
                "Answered advice question with {Generator} using {PlayerCount} players as context",
                generator.Name, context.Count);

            return Results.Ok(new AdviceResponse(
                Question: question,
                Answer: answer,
                ConsideredPlayers: context,
                GeneratedBy: generator.Name
            ));
        })
        .WithName("GetAdvice")
        .WithSummary("Answers a free-text FPL question, grounded in retrieved player data (RAG pattern).");

        return group;
    }
}
