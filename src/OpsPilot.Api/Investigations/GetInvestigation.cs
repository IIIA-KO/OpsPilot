using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.GetInvestigation;
using OpsPilot.Domain;

namespace OpsPilot.Api.Investigations;

internal sealed class GetInvestigation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations/{investigationId:guid}", HandleAsync)
            .WithTags(Tags.Investigations)
            .WithName("GetInvestigation")
            .WithSummary("Get an investigation by its ID.")
            .Produces<InvestigationResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid investigationId,
        GetInvestigationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationDetails> result = await handler.HandleAsync(
            new GetInvestigationQuery(workspaceId, investigationId),
            cancellationToken
        );

        return result switch
        {
            InvestigationDetails details => Results.Ok(InvestigationResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }
}
