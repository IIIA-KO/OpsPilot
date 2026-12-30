using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Demo;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.ListMembers;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class ListMembers : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/members", HandleAsync)
            .RefuseInDemo()
            .WithTags(Tags.Workspaces)
            .WithName("ListMembers")
            .WithSummary("List the people of a workspace, as an Owner or Admin.")
            .Produces<PagedResponse<MemberResponse>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        int? page,
        int? pageSize,
        ListMembersHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<PagedResult<WorkspaceMember>> result =
            await handler.HandleAsync(workspaceId, page, pageSize, cancellationToken);

        return result switch
        {
            PagedResult<WorkspaceMember> members => Results.Ok(
                PagedResponse<MemberResponse>.From(members, MemberResponse.From)
            ),
            Error error => ApiResult.Problem(error),
        };
    }
}
