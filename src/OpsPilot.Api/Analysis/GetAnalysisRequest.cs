using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.GetAnalysisRequest;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class GetAnalysisRequest : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/ai-requests/{requestId:guid}", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("GetAnalysisRequest")
            .WithSummary("Get the exact evidence that was sent to the AI provider.")
            .Produces<AnalysisRequestResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid requestId,
        GetAnalysisRequestHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisRequestDetails> result = await handler.HandleAsync(
            new GetAnalysisRequestQuery(workspaceId, investigationId, requestId),
            cancellationToken
        );

        return result switch
        {
            AnalysisRequestDetails value => Results.Ok(AnalysisRequestResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
