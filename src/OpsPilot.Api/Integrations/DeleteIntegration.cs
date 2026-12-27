using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.DeleteIntegration;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class DeleteIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationManagementPolicy)
            .WithTags(Tags.Integrations)
            .WithName("DeleteIntegration")
            .WithSummary("Delete an integration, as an Owner or Admin. One that investigations use is disabled and loses its credentials.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid integrationId,
        DeleteIntegrationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new DeleteIntegrationCommand(workspaceId, integrationId),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }
}
