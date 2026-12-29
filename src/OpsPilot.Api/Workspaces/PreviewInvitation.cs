using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class PreviewInvitation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/invitations/preview", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.InvitationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("PreviewInvitation")
            .WithSummary("Get what an invitation is for, with its one-time code.")
            .Produces<InvitationPreviewResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        IWorkspaceInvitations invitations,
        CancellationToken cancellationToken
    )
    {
        Result<InvitationPreview> result = await invitations.PreviewAsync(
            WorkspaceRequests.Code(request.Code),
            cancellationToken
        );

        return result switch
        {
            InvitationPreview preview => Results.Ok(InvitationPreviewResponse.From(preview)),
            Error error => ApiResult.Problem(error),
        };
    }

    // A class, because a record would print the code in ToString.
    internal sealed class Request
    {
        public string? Code { get; init; }
    }
}
