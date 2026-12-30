using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;

namespace OpsPilot.Api.Demo;

internal sealed class GetDemo : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        if (!app.IsDemo)
        {
            return;
        }

        app.MapGet("workspaces/{workspaceId:guid}/demo", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.DemoStatePolicy)
            .WithTags(Tags.Demo)
            .WithName("GetDemo")
            .WithSummary("Get the sample system of the demo: its incidents, its health and the current run.")
            .Produces<DemoResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        GetDemoHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<DemoView> result = await handler.HandleAsync(workspaceId, cancellationToken);

        return result switch
        {
            DemoView view => Results.Ok(DemoResponse.From(view)),
            Error error => ApiResult.Problem(error),
        };
    }
}
