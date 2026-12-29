using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.ChangeMemberRole;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Api.Workspaces;

internal sealed class ChangeMemberRole : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/members/{userId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.WorkspaceManagementPolicy)
            .WithTags(Tags.Workspaces)
            .WithName("ChangeMemberRole")
            .WithSummary("Change the role of a member, as an Owner or Admin. Only an Owner can change an Owner or make one.")
            .Produces<MemberResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid userId,
        Request request,
        ChangeMemberRoleHandler handler,
        CancellationToken cancellationToken
    )
    {
        if (WorkspaceRequests.Role(request.Role) is not { } role)
        {
            return ApiResult.Problem(WorkspaceErrors.InvalidRole);
        }

        Result<WorkspaceMember> result = await handler.HandleAsync(workspaceId, userId, role, cancellationToken);

        return result switch
        {
            WorkspaceMember member => Results.Ok(MemberResponse.From(member)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(string? Role);
}
