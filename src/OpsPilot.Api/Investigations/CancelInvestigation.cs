using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Domain;

namespace OpsPilot.Api.Investigations;

internal sealed class CancelInvestigation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/cancel", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.InvestigationCancellationPolicy)
            .WithTags(Tags.Investigations)
            .WithName("CancelInvestigation")
            .WithSummary("Request cancellation of your own investigation, or of any one as an Owner or Admin.")
            .Produces<CancelledInvestigationResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        CancelInvestigationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationDetails> result = await handler.HandleAsync(
            new CancelInvestigationCommand(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            InvestigationDetails details => Results.Accepted(
                value: new CancelledInvestigationResponse(
                    details.Id,
                    InvestigationStatusMapping.ToApi(details.Status),
                    details.CancellationRequested
                )
            ),
            Error error => ApiResult.Problem(error),
        };
    }
}
