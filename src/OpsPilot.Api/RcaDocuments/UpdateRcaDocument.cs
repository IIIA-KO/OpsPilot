using Microsoft.AspNetCore.Mvc;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.RcaDocuments.UpdateRcaDocument;
using OpsPilot.Domain;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Api.RcaDocuments;

internal sealed class UpdateRcaDocument : IEndpoint
{
    // A character takes up to six bytes in JSON, so a valid document can exceed the general limit.
    private const int MaxBodySize = (RcaSections.Count * RcaSections.SectionMaxLength * 6) + 1024;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/rca-document", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.RcaDocumentPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodySize))
            .WithTags(Tags.RcaDocuments)
            .WithName("UpdateRcaDocument")
            .WithSummary("Change the RCA document. A change removes its approval.")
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
        UpdateRcaDocumentHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<RcaDocumentDetails> result = await handler.HandleAsync(
            new UpdateRcaDocumentCommand(workspaceId, investigationId, request.Revision, request.Sections()),
            cancellationToken
        );

        return result switch
        {
            RcaDocumentDetails value => Results.Ok(RcaDocumentResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(
        int? Revision,
        string? Problem,
        string? Resources,
        string? CauseChain,
        string? Impact,
        string? Actions,
        string? Remediations,
        string? Investigation,
        string? OpenQuestions
    )
    {
        public Result<RcaSections> Sections() =>
            RcaSections.Create(
                this.Problem,
                this.Resources,
                this.CauseChain,
                this.Impact,
                this.Actions,
                this.Remediations,
                this.Investigation,
                this.OpenQuestions
            );
    }
}
