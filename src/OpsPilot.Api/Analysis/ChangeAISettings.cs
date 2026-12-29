using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChangeAISettings;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class ChangeAISettings : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/ai-settings", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AISettingsPolicy)
            .WithTags(Tags.Analysis)
            .WithName("ChangeAISettings")
            .WithSummary("Enable or disable AI analysis, let the AI ask for more evidence and choose the default AI provider, as an Owner or Admin. Evidence goes only to a provider that the workspace consented to.")
            .Produces<AISettingsResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Request request,
        ChangeAISettingsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AISettings> result = await handler.HandleAsync(
            new ChangeAISettingsCommand(workspaceId, request.AnalysisEnabled, request.DefaultProviderId, request.EvidenceRequestsEnabled),
            cancellationToken
        );

        return result switch
        {
            AISettings value => Results.Ok(AISettingsResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(bool? AnalysisEnabled, Guid? DefaultProviderId, bool? EvidenceRequestsEnabled);
}
