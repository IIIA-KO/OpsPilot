using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.GetIntegration;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class GetIntegration : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/integrations/{integrationId:guid}", HandleAsync)
            .WithTags(Tags.Integrations)
            .WithName("GetIntegration")
            .WithSummary("Get an integration with its configuration, as an Owner or Admin.")
            .Produces<IntegrationResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid integrationId,
        GetIntegrationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails> result = await handler.HandleAsync(
            new GetIntegrationQuery(workspaceId, integrationId),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails details => Results.Ok(IntegrationResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }
}
