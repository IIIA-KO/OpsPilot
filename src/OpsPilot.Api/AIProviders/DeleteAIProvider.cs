using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.DeleteAIProvider;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class DeleteAIProvider : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("workspaces/{workspaceId:guid}/ai-providers/{providerId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AIProviderManagementPolicy)
            .WithTags(Tags.AIProviders)
            .WithName("DeleteAIProvider")
            .WithSummary("Delete an AI provider and its API key, as an Owner or Admin. Its results stay, and no other provider takes its place.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid providerId,
        DeleteAIProviderHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderDetails> result = await handler.HandleAsync(
            new DeleteAIProviderCommand(workspaceId, providerId),
            cancellationToken
        );

        return result switch
        {
            AIProviderDetails => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }
}
