using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.RetryInvestigation;
using OpsPilot.Domain;

namespace OpsPilot.Api.Investigations;

internal sealed class RetryInvestigation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/retry", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.InvestigationCreationPolicy)
            .WithTags(Tags.Investigations)
            .WithName("RetryInvestigation")
            .WithSummary("Retry a failed investigation.")
            .Produces<AcceptedInvestigationResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        RetryInvestigationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationDetails> result = await handler.HandleAsync(
            new RetryInvestigationCommand(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            InvestigationDetails details => AcceptedInvestigationResponse.Accepted(details),
            Error error => ApiResult.Problem(error),
        };
    }
}
