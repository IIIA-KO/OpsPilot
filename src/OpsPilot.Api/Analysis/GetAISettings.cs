using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.GetAISettings;
using OpsPilot.Domain;

namespace OpsPilot.Api.Analysis;

internal sealed class GetAISettings : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/ai-settings", HandleAsync)
            .WithTags(Tags.Analysis)
            .WithName("GetAISettings")
            .WithSummary("Get whether AI analysis is enabled for the workspace, and its default AI provider.")
            .Produces<AISettingsResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        GetAISettingsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AISettings> result = await handler.HandleAsync(
            new GetAISettingsQuery(workspaceId),
            cancellationToken
        );

        return result switch
        {
            AISettings value => Results.Ok(AISettingsResponse.From(value)),
            Error error => ApiResult.Problem(error),
        };
    }
}
