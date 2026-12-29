using OpsPilot.Api.Accounts;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class AcceptInvitation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/invitations/accept", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.InvitationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("AcceptInvitation")
            .WithSummary("Join the workspace of an invitation with the signed-in account.")
            .Produces<AcceptedInvitationResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        ICurrentUser currentUser,
        IWorkspaceInvitations invitations,
        CancellationToken cancellationToken
    )
    {
        Result<ProvisionedAccount> result = await invitations.AcceptAsync(
            WorkspaceRequests.Code(request.Code),
            currentUser.UserId,
            context.ClientInfo,
            cancellationToken
        );

        return result switch
        {
            ProvisionedAccount account => Results.Ok(new AcceptedInvitationResponse(account.WorkspaceId)),
            Error error => ApiResult.Problem(error),
        };
    }

    // A class, because a record would print the code in ToString.
    internal sealed class Request
    {
        public string? Code { get; init; }
    }
}
