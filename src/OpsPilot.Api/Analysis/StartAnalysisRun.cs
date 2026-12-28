using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.StartAnalysisRun;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class StartAnalysisRun : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/analysis-runs", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AnalysisRunPolicy)
            .WithTags(Tags.Analysis)
            .WithName("StartAnalysisRun")
            .WithSummary("Analyze the stored evidence of a completed investigation again with a chosen AI provider. The earlier results stay.")
            .Produces<AnalysisRunResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        Request request,
        StartAnalysisRunHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisRunDetails> result = await handler.HandleAsync(
            new StartAnalysisRunCommand(workspaceId, investigationId, request.ProviderId),
            cancellationToken
        );

        return result switch
        {
            AnalysisRunDetails run => Results.Accepted(
                $"/api/v1/workspaces/{workspaceId}/investigations/{investigationId}/analysis-runs",
                AnalysisRunResponse.From(run)
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(Guid? ProviderId);
}
