using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ListAnalysisRuns;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class ListAnalysisRuns : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/analysis-runs", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("ListAnalysisRuns")
            .WithSummary("List the repeated analyses of an investigation with their status.")
            .Produces<AnalysisRunListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListAnalysisRunsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisRunList> result = await handler.HandleAsync(
            new ListAnalysisRunsQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            AnalysisRunList list => Results.Ok(AnalysisRunListResponse.From(list)),
            Error error => ApiResult.Problem(error),
        };
    }
}
