using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ReplaceCredentials;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class ReplaceIntegrationCredentials : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}/credentials", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationManagementPolicy)
            .WithTags(Tags.Integrations)
            .WithName("ReplaceIntegrationCredentials")
            .WithSummary("Replace the credentials of an integration, or remove them with the type none, as an Owner or Admin.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid integrationId,
        CredentialsRequest request,
        ReplaceCredentialsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new ReplaceCredentialsCommand(workspaceId, integrationId, request.ToInput()),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }
}
