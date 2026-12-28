using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.GetAnalysis;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class GetAnalysisResult : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/results/{version:int}", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("GetAnalysisResult")
            .WithSummary("Get one result of an investigation by its version.")
            .Produces<AnalysisResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        int version,
        GetAnalysisHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AnalysisDetails> result = await handler.HandleAsync(
            new GetAnalysisQuery(workspaceId, investigationId, version),
            cancellationToken
        );

        return result switch
        {
            AnalysisDetails value => Results.Ok(AnalysisResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
