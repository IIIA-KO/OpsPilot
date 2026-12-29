using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.RcaDocuments.ApproveRcaDocument;
using OpsPilot.Domain;

namespace OpsPilot.Api.RcaDocuments;

internal sealed class ApproveRcaDocument : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/rca-document/approve", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.RcaDocumentPolicy)
            .WithTags(Tags.RcaDocuments)
            .WithName("ApproveRcaDocument")
            .WithSummary("Approve the revision of the RCA document that you have read.")
            .Produces<RcaDocumentResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        Request request,
        ApproveRcaDocumentHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<RcaDocumentDetails> result = await handler.HandleAsync(
            new ApproveRcaDocumentCommand(workspaceId, investigationId, request.Revision),
            cancellationToken
        );

        return result switch
        {
            RcaDocumentDetails value => Results.Ok(RcaDocumentResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(int? Revision);
}
