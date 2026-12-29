using System.Security.Claims;
using OpsPilot.Api.Accounts;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.CreateInvitation;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Api.Workspaces;

internal sealed class CreateInvitation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("workspaces/{workspaceId:guid}/invitations", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.WorkspaceManagementPolicy)
            .WithTags(Tags.Workspaces)
            .WithName("CreateInvitation")
            .WithSummary("Invite a person by email address, as an Owner or Admin. Returns the one-time code once; a new invitation for the same address replaces the old one.")
            .Produces<IssuedInvitationResponse>(StatusCodes.Status201Created)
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
        ClaimsPrincipal user,
        CreateInvitationHandler handler,
        CancellationToken cancellationToken
    )
    {
        string? email = AccountRequests.Present(request.Email, AccountLimits.EmailMaxLength);
        WorkspaceRole? parsed = WorkspaceRequests.Role(request.Role);
        if (email is null || parsed is not { } role)
        {
            return ApiResult.Problem(AccountRequests.Missing(
                (email, InvitationErrors.InvalidEmail),
                (parsed?.ToString(), WorkspaceErrors.InvalidRole)
            ));
        }

        Result<IssuedInvitation> result = await handler.HandleAsync(
            workspaceId,
            Guid.Parse(user.FindFirstValue(ClaimTypes.Sid)!),
            email,
            role,
            cancellationToken
        );

        return result switch
        {
            IssuedInvitation issued => Results.Json(
                new IssuedInvitationResponse
                {
                    Invitation = InvitationResponse.From(issued.Invitation),
                    Code = issued.Code,
                },
                statusCode: StatusCodes.Status201Created
            ),
            // Answered only when the session ended while the request was waiting.
            Error { Code: var code } when code == AccountErrors.InvalidCredentials.Code => Results.Unauthorized(),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(string? Email, string? Role);
}
