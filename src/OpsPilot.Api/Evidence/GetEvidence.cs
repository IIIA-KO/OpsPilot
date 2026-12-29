using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Evidence.GetEvidence;
using OpsPilot.Domain;

namespace OpsPilot.Api.Evidence;

internal sealed class GetEvidence : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/evidence/{evidenceId:guid}", HandleAsync)
            .WithTags(Tags.Evidence)
            .WithName("GetEvidence")
            .WithSummary("Get one piece of evidence with its content.")
            .Produces<EvidenceResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid evidenceId,
        GetEvidenceHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<EvidenceSummary> result = await handler.HandleAsync(
            new GetEvidenceQuery(workspaceId, investigationId, evidenceId),
            cancellationToken
        );

        return result switch
        {
            EvidenceSummary value => Results.Ok(EvidenceResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
