using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Evidence.ListEvidenceCollections;
using OpsPilot.Domain;

namespace OpsPilot.Api.Evidence;

internal sealed class ListEvidenceCollections : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/evidence-collections", HandleAsync)
            .WithTags(Tags.Evidence)
            .WithName("ListEvidenceCollections")
            .WithSummary("List what every source returned, also the failed queries.")
            .Produces<EvidenceCollectionListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListEvidenceCollectionsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<EvidenceCollectionList> result = await handler.HandleAsync(
            new ListEvidenceCollectionsQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            EvidenceCollectionList value => Results.Ok(EvidenceCollectionListResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
