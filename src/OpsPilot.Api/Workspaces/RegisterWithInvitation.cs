using OpsPilot.Api.Accounts;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;

namespace OpsPilot.Api.Workspaces;

internal sealed class RegisterWithInvitation : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/invitations/register", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AnonymousAuthenticationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("RegisterWithInvitation")
            .WithSummary("Create the account that an invitation is for and join its workspace. Works while registration is off.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        IWorkspaceInvitations invitations,
        CancellationToken cancellationToken
    )
    {
        string? displayName = AccountRequests.Present(request.DisplayName, AccountLimits.DisplayNameMaxLength);
        string? password = AccountRequests.Present(request.Password, AccountLimits.PasswordMaxLength);
        if (displayName is null || password is null)
        {
            return ApiResult.Problem(AccountRequests.Missing(
                (displayName, AccountErrors.InvalidDisplayName),
                (password, AccountErrors.InvalidPassword)
            ));
        }

        Result<ProvisionedAccount> result = await invitations.RegisterAsync(
            WorkspaceRequests.Code(request.Code),
            displayName,
            password,
            context.ClientInfo,
            cancellationToken
        );

        return result switch
        {
            ProvisionedAccount => Results.NoContent(),
            Error error => ApiResult.Problem(error),
        };
    }

    // A class, because a record would print the code and the password in ToString.
    internal sealed class Request
    {
        public string? Code { get; init; }

        public string? DisplayName { get; init; }

        public string? Password { get; init; }
    }
}
