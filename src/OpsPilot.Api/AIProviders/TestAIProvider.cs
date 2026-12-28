using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.AIProviders.TestAIProvider;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class TestAIProvider : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/ai-providers/{providerId:guid}/test", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AIProviderTestPolicy)
            .WithTags(Tags.AIProviders)
            .WithName("TestAIProvider")
            .WithSummary("Test the connection of an AI provider with a short request that holds no workspace data, as an Owner or Admin.")
            .Produces<AIProviderTestResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid providerId,
        TestAIProviderHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderTest> result = await handler.HandleAsync(
            new TestAIProviderCommand(workspaceId, providerId),
            cancellationToken
        );

        return result switch
        {
            AIProviderTest test => Results.Ok(AIProviderTestResponse.From(test)),
            Error error => ApiResult.Problem(error),
        };
    }
}
