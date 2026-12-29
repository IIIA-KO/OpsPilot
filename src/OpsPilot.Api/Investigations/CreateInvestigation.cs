using Microsoft.AspNetCore.Mvc;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Domain;

namespace OpsPilot.Api.Investigations;

internal sealed class CreateInvestigation : IEndpoint
{
    private const string IdempotencyKeyHeader = "Idempotency-Key";

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.InvestigationCreationPolicy)
            .WithTags(Tags.Investigations)
            .WithName("CreateInvestigation")
            .WithSummary("Create an investigation and accept it for processing.")
            .Produces<AcceptedInvestigationResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Request request,
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        HttpRequest httpRequest,
        CreateInvestigationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationDetails> result = await handler.HandleAsync(
            new CreateInvestigationCommand(
                workspaceId,
                request.Title,
                request.Description,
                request.TimeRange?.From,
                request.TimeRange?.To,
                request.IntegrationIds,
                httpRequest.Headers[IdempotencyKeyHeader].Count switch
                {
                    0 => null,
                    1 => idempotencyKey ?? string.Empty,
                    _ => string.Empty,
                },
                request.Context?.ServiceName,
                request.Impact
            ),
            cancellationToken
        );

        return result switch
        {
            InvestigationDetails details => AcceptedInvestigationResponse.Accepted(details),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(
        string? Title,
        string? Description,
        string? Impact,
        TimeRangeRequest? TimeRange,
        IReadOnlyList<Guid>? IntegrationIds,
        ContextRequest? Context
    );

    internal sealed record ContextRequest(string? ServiceName);

    internal sealed record TimeRangeRequest(DateTimeOffset? From, DateTimeOffset? To);
}
