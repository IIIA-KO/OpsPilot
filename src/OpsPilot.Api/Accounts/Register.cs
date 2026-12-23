using Microsoft.Extensions.Options;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;

namespace OpsPilot.Api.Accounts;

internal sealed class Register : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/register", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AnonymousAuthenticationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("Register")
            .WithSummary("Create an account without a workspace, if registration is enabled.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        IAccountService accounts,
        IOptions<AccountAccessOptions> options,
        CancellationToken cancellationToken
    )
    {
        if (!options.Value.RegistrationEnabled)
        {
            return ApiResult.Problem(AccountErrors.RegistrationDisabled);
        }

        string? email = AccountRequests.Present(request.Email, AccountLimits.EmailMaxLength);
        string? displayName = AccountRequests.Present(request.DisplayName, AccountLimits.DisplayNameMaxLength);
        string? password = AccountRequests.Present(request.Password, AccountLimits.PasswordMaxLength);
        if (email is null || displayName is null || password is null)
        {
            return ApiResult.Problem(AccountRequests.Missing(
                (email, AccountErrors.InvalidEmail),
                (displayName, AccountErrors.InvalidDisplayName),
                (password, AccountErrors.InvalidPassword)
            ));
        }

        Result<Guid> result = await accounts.RegisterAsync(
            email,
            displayName,
            password,
            context.ClientInfo,
            cancellationToken
        );

        // This response alone does not reveal an account. Registering and then signing in still does.
        return result switch
        {
            Guid => Results.Accepted(),
            Error error => error.Code == AccountErrors.EmailTaken.Code ? Results.Accepted() : ApiResult.Problem(error),
        };
    }

    internal sealed record Request(string? Email, string? DisplayName, string? Password);
}
