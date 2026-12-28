using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.AIProviders.ListAIProviders;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class ListAIProviders : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/ai-providers", HandleAsync)
            .WithTags(Tags.AIProviders)
            .WithName("ListAIProviders")
            .WithSummary("List the AI providers of a workspace.")
            .Produces<AIProviderListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        ListAIProvidersHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderList> result = await handler.HandleAsync(
            new ListAIProvidersQuery(workspaceId),
            cancellationToken
        );

        return result switch
        {
            AIProviderList list => Results.Ok(AIProviderListResponse.From(list)),
            Error error => ApiResult.Problem(error),
        };
    }
}
