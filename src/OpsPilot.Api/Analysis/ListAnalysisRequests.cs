using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ListAnalysisRequests;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class ListAnalysisRequests : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/ai-requests", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("ListAnalysisRequests")
            .WithSummary("List what was sent to the AI provider for an investigation.")
            .Produces<AnalysisRequestListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListAnalysisRequestsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisRequestList> result = await handler.HandleAsync(
            new ListAnalysisRequestsQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            AnalysisRequestList value => Results.Ok(AnalysisRequestListResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
