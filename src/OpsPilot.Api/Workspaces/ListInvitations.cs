using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Workspaces.ListInvitations;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class ListInvitations : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/invitations", HandleAsync)
            .WithTags(Tags.Workspaces)
            .WithName("ListInvitations")
            .WithSummary("List the open invitations of a workspace, as an Owner or Admin. The link is never returned again.")
            .Produces<InvitationListResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        ListInvitationsHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<InvitationList> result = await handler.HandleAsync(workspaceId, cancellationToken);

        return result switch
        {
            InvitationList list => Results.Ok(
                new InvitationListResponse([.. list.Items.Select(InvitationResponse.From)])
            ),
            Error error => ApiResult.Problem(error),
        };
    }
}
