using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.GetAIProvider;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class GetAIProvider : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/ai-providers/{providerId:guid}", HandleAsync)
            .WithTags(Tags.AIProviders)
            .WithName("GetAIProvider")
            .WithSummary("Get an AI provider with its address and limits, as an Owner or Admin. The API key is never returned.")
            .Produces<AIProviderResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid providerId,
        GetAIProviderHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderDetails> result = await handler.HandleAsync(
            new GetAIProviderQuery(workspaceId, providerId),
            cancellationToken
        );

        return result switch
        {
            AIProviderDetails details => Results.Ok(AIProviderResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }
}
