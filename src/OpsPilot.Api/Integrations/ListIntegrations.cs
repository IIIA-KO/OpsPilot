using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ListIntegrations;
using OpsPilot.Domain;

namespace OpsPilot.Api.Integrations;

internal sealed class ListIntegrations : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/integrations", HandleAsync)
            .WithTags(Tags.Integrations)
            .WithName("ListIntegrations")
            .WithSummary("List the integrations of a workspace.")
            .Produces<IntegrationListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        ListIntegrationsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationDetails[]> result = await handler.HandleAsync(
            new ListIntegrationsQuery(workspaceId),
            cancellationToken
        );

        return result switch
        {
            IntegrationDetails[] integrations => Results.Ok(
                new IntegrationListResponse([.. integrations.Select(IntegrationSummaryResponse.From)])
            ),
            Error error => ApiResult.Problem(error),
        };
    }
}
