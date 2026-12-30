using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.Investigations;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Demo;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;

namespace OpsPilot.Api.Demo;

internal sealed class InvestigateDemoRun : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        if (!app.IsLiveDemo)
        {
            return;
        }

        app.MapPost("workspaces/{workspaceId:guid}/demo/runs/{runId:guid}/investigate", HandleAsync)
            .AllowInLiveDemo()
            .RequireRateLimiting(RateLimitingExtensions.DemoPolicy)
            .WithTags(Tags.Demo)
            .WithName("InvestigateDemoRun")
            .WithSummary("Investigate an incident run. Every visitor of a run gets the same investigation.")
            .Produces<AcceptedInvestigationResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid runId,
        InvestigateDemoRunHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationDetails> result = await handler.HandleAsync(workspaceId, runId, cancellationToken);

        return result switch
        {
            InvestigationDetails details => AcceptedInvestigationResponse.Accepted(details),
            Error error => ApiResult.Problem(error),
        };
    }
}
