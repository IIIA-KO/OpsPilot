using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.RenameWorkspace;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class RenameWorkspace : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.WorkspaceManagementPolicy)
            .WithTags(Tags.Workspaces)
            .WithName("RenameWorkspace")
            .WithSummary("Change the name of a workspace, as an Owner or Admin.")
            .Produces<WorkspaceResponse>()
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
        RenameWorkspaceHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<WorkspaceDetails> result = await handler.HandleAsync(workspaceId, request.Name, cancellationToken);

        return result switch
        {
            WorkspaceDetails workspace => Results.Ok(WorkspaceResponse.From(workspace)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(string? Name);
}
