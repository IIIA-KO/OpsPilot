using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Workspaces.RevokeInvitation;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class RevokeInvitation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete("workspaces/{workspaceId:guid}/invitations/{invitationId:guid}", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.WorkspaceManagementPolicy)
            .WithTags(Tags.Workspaces)
            .WithName("RevokeInvitation")
            .WithSummary("Withdraw an open invitation, as an Owner or Admin.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid invitationId,
        RevokeInvitationHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result result = await handler.HandleAsync(workspaceId, invitationId, cancellationToken);

        return result switch
        {
            Success => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }
}
