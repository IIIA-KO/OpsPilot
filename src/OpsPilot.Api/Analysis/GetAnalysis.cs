using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.GetAnalysis;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class GetAnalysis : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/result", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("GetAnalysis")
            .WithSummary("Get the main AI analysis of a completed investigation, with a draft of the root cause analysis.")
            .Produces<AnalysisResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        GetAnalysisHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisDetails> result = await handler.HandleAsync(
            new GetAnalysisQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            AnalysisDetails value => Results.Ok(AnalysisResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
