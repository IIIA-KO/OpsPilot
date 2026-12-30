using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Demo;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Demo;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.RcaDocuments.CreateRcaDocument;
using OpsPilot.Domain;

namespace OpsPilot.Api.RcaDocuments;

internal sealed class CreateRcaDocument : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/rca-document", HandleAsync)
            .AllowInLiveDemo()
            .RequireRateLimiting(RateLimitingExtensions.RcaDocumentPolicy)
            .WithTags(Tags.RcaDocuments)
            .WithName("CreateRcaDocument")
            .WithSummary("Create the RCA document from a result of the analysis, or write it again.")
            .Produces<RcaDocumentResponse>()
            .Produces<RcaDocumentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        Request? request,
        CreateRcaDocumentHandler handler,
        DemoOptions demo,
        CancellationToken cancellationToken
    )
    {
        if (demo.Enabled && (request?.ResultVersion is not null || request?.ReplacedRevision is not null))
        {
            return ApiResult.Problem(DemoErrors.NotAllowed);
        }

        Result<RcaDocumentDetails> result = await handler.HandleAsync(
            new CreateRcaDocumentCommand(workspaceId, investigationId, request?.ResultVersion, request?.ReplacedRevision),
            cancellationToken
        );

        return result switch
        {
            RcaDocumentDetails value when request?.ReplacedRevision is not null => Results.Ok(RcaDocumentResponse.From(value)),
            RcaDocumentDetails value => Results.Created(
                $"/api/v1/workspaces/{workspaceId}/investigations/{investigationId}/rca-document",
                RcaDocumentResponse.From(value)
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(int? ResultVersion, int? ReplacedRevision);
}
