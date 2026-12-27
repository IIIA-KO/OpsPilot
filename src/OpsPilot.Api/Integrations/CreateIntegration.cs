using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.CreateIntegration;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class CreateIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/integrations", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.IntegrationManagementPolicy)
            .WithTags(Tags.Integrations)
            .WithName("CreateIntegration")
            .WithSummary("Create an integration, as an Owner or Admin.")
            .Produces<IntegrationSummaryResponse>(StatusCodes.Status201Created)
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
        CreateIntegrationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new CreateIntegrationCommand(
                workspaceId,
                request.Name,
                IntegrationMapping.FromApi(request.Provider),
                request.Configuration?.ToInput(),
                request.Credentials?.ToInput()
            ),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails details => Results.Created(
                $"/api/v1/workspaces/{workspaceId}/integrations/{details.Id}",
                IntegrationSummaryResponse.From(details)
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(
        string? Name,
        string? Provider,
        ConfigurationRequest? Configuration,
        CredentialsRequest? Credentials
    );
}
