using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.UpdateAIProvider;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class UpdateAIProvider : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/ai-providers/{providerId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AIProviderManagementPolicy)
            .WithTags(Tags.AIProviders)
            .WithName("UpdateAIProvider")
            .WithSummary("Update an AI provider, as an Owner or Admin. A new scheme, host or port needs the API key again, and any new address needs consent again.")
            .Produces<AIProviderResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid providerId,
        Request request,
        UpdateAIProviderHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderDetails> result = await handler.HandleAsync(
            new UpdateAIProviderCommand(workspaceId, providerId, request.ToInput()),
            cancellationToken
        );

        return result switch
        {
            AIProviderDetails details => Results.Ok(AIProviderResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed class Request : AIProviderRequest;
}
