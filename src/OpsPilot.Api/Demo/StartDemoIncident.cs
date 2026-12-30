using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;

namespace OpsPilot.Api.Demo;

internal sealed class StartDemoIncident : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        if (!app.IsLiveDemo)
        {
            return;
        }

        app.MapPost("workspaces/{workspaceId:guid}/demo/incidents/{incidentId}/start", HandleAsync)
            .AllowInLiveDemo()
            .RequireRateLimiting(RateLimitingExtensions.DemoPolicy)
            .WithTags(Tags.Demo)
            .WithName("StartDemoIncident")
            .WithSummary("Start one of the fixed incidents in the sample system.")
            .Produces<DemoResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        string incidentId,
        StartDemoIncidentHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<DemoView> result = await handler.HandleAsync(workspaceId, incidentId, cancellationToken);

        return result switch
        {
            DemoView view => Results.Ok(DemoResponse.From(view)),
            Error error => ApiResult.Problem(error),
        };
    }
}
