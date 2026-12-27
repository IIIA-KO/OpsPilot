using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ChangeAvailability;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class EnableIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}/enable", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationManagementPolicy)
            .WithTags(Tags.Integrations)
            .WithName("EnableIntegration")
            .WithSummary("Enable a disabled integration, as an Owner or Admin. It stays pending until it is tested.")
            .Produces<IntegrationSummaryResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid integrationId,
        ChangeAvailabilityHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new ChangeAvailabilityCommand(workspaceId, integrationId, Enabled: true),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails details => Results.Ok(IntegrationSummaryResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }
}
