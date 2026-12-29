using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Evidence.ListEvidence;
using OpsPilot.Domain;

namespace OpsPilot.Api.Evidence;

internal sealed class ListEvidence : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/evidence", HandleAsync)
            .WithTags(Tags.Evidence)
            .WithName("ListEvidence")
            .WithSummary("List the evidence of an investigation in the order of the events. Logs come without their content.")
            .Produces<EvidenceListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListEvidenceHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<EvidenceList> result = await handler.HandleAsync(
            new ListEvidenceQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            EvidenceList value => Results.Ok(EvidenceListResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
