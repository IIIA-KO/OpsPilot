using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.RcaDocuments.GetRcaDocument;
using OpsPilot.Domain;

namespace OpsPilot.Api.RcaDocuments;

internal sealed class GetRcaDocument : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/rca-document", HandleAsync)
            .WithTags(Tags.RcaDocuments)
            .WithName("GetRcaDocument")
            .WithSummary("Get the RCA document of an investigation.")
            .Produces<RcaDocumentResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        GetRcaDocumentHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<RcaDocumentDetails> result = await handler.HandleAsync(
            new GetRcaDocumentQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            RcaDocumentDetails value => Results.Ok(RcaDocumentResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
