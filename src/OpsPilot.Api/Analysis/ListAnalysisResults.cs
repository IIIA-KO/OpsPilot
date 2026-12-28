using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ListAnalysisResults;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class ListAnalysisResults : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/results", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("ListAnalysisResults")
            .WithSummary("List the results of all analyses of an investigation, and which one is the main result.")
            .Produces<AnalysisResultListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListAnalysisResultsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisResultList> result = await handler.HandleAsync(
            new ListAnalysisResultsQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            AnalysisResultList list => Results.Ok(AnalysisResultListResponse.From(list)),
            Error error => ApiResult.Problem(error),
        };
    }
}
