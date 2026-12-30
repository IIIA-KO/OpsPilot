using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;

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

    private static async Task<IResult> HandleAsync(
        IWorkspaceSetup setup,
        DemoOptions demo,
        CancellationToken cancellationToken
    ) =>
        // A demo is set up by a command, and its setup endpoint refuses every code.
        Results.Ok(new Response(!demo.Enabled && await setup.IsAvailableAsync(cancellationToken), demo.Enabled));

    internal sealed record Response(bool Available, bool Demo);
}
