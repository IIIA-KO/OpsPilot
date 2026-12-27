using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.UpdateIntegration;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class UpdateIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationManagementPolicy)
            .WithTags(Tags.Integrations)
            .WithName("UpdateIntegration")
            .WithSummary("Update an integration, as an Owner or Admin. A new scheme, host or port needs the credentials again.")
            .Produces<IntegrationSummaryResponse>()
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
        Request request,
        UpdateIntegrationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new UpdateIntegrationCommand(
                workspaceId,
                integrationId,
                request.Name,
                request.Configuration?.ToInput(),
                request.Credentials?.ToInput()
            ),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails details => Results.Ok(IntegrationSummaryResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(string? Name, ConfigurationRequest? Configuration, CredentialsRequest? Credentials);
}
