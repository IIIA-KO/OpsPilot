using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.GetWorkspace;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class GetWorkspace : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}", HandleAsync)
            .WithTags(Tags.Workspaces)
            .WithName("GetWorkspace")
            .WithSummary("Get a workspace.")
            .Produces<WorkspaceResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        GetWorkspaceHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<WorkspaceDetails> result = await handler.HandleAsync(workspaceId, cancellationToken);

        return result switch
        {
            WorkspaceDetails workspace => Results.Ok(WorkspaceResponse.From(workspace)),
            Error error => ApiResult.Problem(error),
        };
    }
}
