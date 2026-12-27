using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations.TestIntegration;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class TestIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}/test", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationTestPolicy)
            .WithTags(Tags.Integrations)
            .WithName("TestIntegration")
            .WithSummary("Test the connection of an integration, as an Owner or Admin.")
            .Produces<ConnectionTestResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid integrationId,
        TestIntegrationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<ConnectionTest> result = await handler.HandleAsync(
            new TestIntegrationCommand(workspaceId, integrationId),
            cancellationToken
        );

        return result switch
        {
            ConnectionTest test => Results.Ok(ConnectionTestResponse.From(test)),
            Error error => ApiResult.Problem(error),
        };
    }
}
