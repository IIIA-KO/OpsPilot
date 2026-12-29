using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Workspaces.RemoveMember;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class RemoveMember : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("workspaces/{workspaceId:guid}/members/{userId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.WorkspaceManagementPolicy)
            .WithTags(Tags.Workspaces)
            .WithName("RemoveMember")
            .WithSummary("Remove a person from a workspace, as an Owner or Admin. Their account stays.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid userId,
        RemoveMemberHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result result = await handler.HandleAsync(workspaceId, userId, cancellationToken);

        return result switch
        {
            Success => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }
}
