using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Evidence.ListEvidenceRequests;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Api.Analysis;

internal sealed class ListEvidenceRequests : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/evidence-requests", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("ListEvidenceRequests")
            .WithSummary("List the evidence that the AI asked for, with the outcome of every request, also the rejected ones.")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        ListEvidenceRequestsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<EvidenceRequestList> result = await handler.HandleAsync(
            new ListEvidenceRequestsQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            EvidenceRequestList value => Results.Ok(new Response([.. value.Items.Select(Item.Of)])),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Response(IReadOnlyList<Item> Items);

    internal sealed record Item(
        Guid Id,
        int Round,
        string? Signal,
        string? ServiceName,
        DateTimeOffset? From,
        DateTimeOffset? To,
        string? Reason,
        string Outcome,
        Failure? Error,
        int ItemCount,
        int WithheldCount,
        bool IsTruncated,
        DateTimeOffset? CoveredUntil,
        DateTimeOffset CreatedAt
    )
    {
        public static Item Of(EvidenceRequest request) =>
            new(
                request.Id,
                request.Round,
                request.Signal,
                request.ServiceName,
                request.From,
                request.To,
                request.Reason,
                request.Outcome switch
                {
                    EvidenceRequestOutcome.Collected => "collected",
                    EvidenceRequestOutcome.NoData => "no-data",
                    EvidenceRequestOutcome.Failed => "failed",
                    EvidenceRequestOutcome.Rejected => "rejected",
                    _ => throw new ArgumentOutOfRangeException(nameof(request), request.Outcome, null),
                },
                request.ErrorCode is { } code ? new Failure(code, request.ErrorMessage) : null,
                request.ItemCount,
                request.WithheldCount,
                request.IsTruncated,
                request.CoveredUntil,
                request.CreatedAt
            );
    }

    internal sealed record Failure(string Code, string? Message);
}
