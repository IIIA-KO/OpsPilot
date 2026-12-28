using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.CreateAIProvider;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class CreateAIProvider : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/ai-providers", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AIProviderManagementPolicy)
            .WithTags(Tags.AIProviders)
            .WithName("CreateAIProvider")
            .WithSummary("Add an AI provider, as an Owner or Admin. It gets no evidence until the workspace consents.")
            .Produces<AIProviderResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Request request,
        CreateAIProviderHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderDetails> result = await handler.HandleAsync(
            new CreateAIProviderCommand(workspaceId, AIProviderMapping.FromApi(request.Provider), request.ToInput()),
            cancellationToken
        );

        return result switch
        {
            AIProviderDetails details => Results.Created(
                $"/api/v1/workspaces/{workspaceId}/ai-providers/{details.Id}",
                AIProviderResponse.From(details)
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed class Request : AIProviderRequest
    {
        public string? Provider { get; init; }
    }
}
