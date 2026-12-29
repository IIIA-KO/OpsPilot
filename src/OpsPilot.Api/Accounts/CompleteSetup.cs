using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Api.Accounts;

internal sealed class CompleteSetup : IEndpoint
{
    private const int CodeMaxLength = 100;

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/setup", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AnonymousAuthenticationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("CompleteSetup")
            .WithSummary("Create the first Owner and workspace with the operator's one-time setup code.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        IWorkspaceSetup setup,
        CancellationToken cancellationToken
    )
    {
        string? code = AccountRequests.Present(request.Code, CodeMaxLength);
        string? email = AccountRequests.Present(request.Email, AccountLimits.EmailMaxLength);
        string? displayName = AccountRequests.Present(request.DisplayName, AccountLimits.DisplayNameMaxLength);
        string? password = AccountRequests.Present(request.Password, AccountLimits.PasswordMaxLength);
        string? workspaceName = AccountRequests.Present(request.WorkspaceName, WorkspaceLimits.NameMaxLength);
        if (code is null || email is null || displayName is null || password is null || workspaceName is null)
        {
            return ApiResult.Problem(AccountRequests.Missing(
                (code, AccountErrors.InvalidSetupCode),
                (email, AccountErrors.InvalidEmail),
                (displayName, AccountErrors.InvalidDisplayName),
                (password, AccountErrors.InvalidPassword),
                (workspaceName, WorkspaceErrors.InvalidName)
            ));
        }

        Result<ProvisionedAccount> result = await setup.ClaimAsync(
            code,
            new NewOwner(email, displayName, password, workspaceName, request.WorkspaceSlug),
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

        public string? Email { get; init; }

        public string? DisplayName { get; init; }

        public string? Password { get; init; }

        public string? WorkspaceName { get; init; }

        public string? WorkspaceSlug { get; init; }
    }
}
