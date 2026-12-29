using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed class GetSetup : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("auth/setup", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.SetupStatusPolicy)
            .WithTags(Tags.Authentication)
            .WithName("GetSetup")
            .WithSummary("Get whether this installation still waits for its first Owner.")
            .Produces<Response>()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(IWorkspaceSetup setup, CancellationToken cancellationToken) =>
        Results.Ok(new Response(await setup.IsAvailableAsync(cancellationToken)));

    internal sealed record Response(bool Available);
}
