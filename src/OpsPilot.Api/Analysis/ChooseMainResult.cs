using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChooseMainResult;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class ChooseMainResult : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/main-result", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AnalysisRunPolicy)
            .WithTags(Tags.Analysis)
            .WithName("ChooseMainResult")
            .WithSummary("Choose which result people see first.")
            .Produces<AnalysisResponse>()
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
        ChooseMainResultHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisDetails> result = await handler.HandleAsync(
            new ChooseMainResultCommand(workspaceId, investigationId, request.Version),
            cancellationToken
        );

        return result switch
        {
            AnalysisDetails value => Results.Ok(AnalysisResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(int? Version);
}
