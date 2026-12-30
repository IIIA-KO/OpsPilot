using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;

namespace OpsPilot.Api.Accounts;

internal sealed class Login : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/login", HandleAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingExtensions.AnonymousAuthenticationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("Login")
            .WithSummary("Sign in and start a new session.")
            .Produces<AccountResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        IAccountService accounts,
        AccountSignIn signIn,
        DemoOptions demo,
        CancellationToken cancellationToken
    )
    {
        string? email = AccountRequests.Present(request.Email, AccountLimits.EmailMaxLength);
        string? password = AccountRequests.Present(request.Password, AccountLimits.PasswordMaxLength);
        if (email is null || password is null)
        {
            return ApiResult.Problem(AccountRequests.Missing(
                (email, AccountErrors.InvalidEmail),
                (password, AccountErrors.InvalidPassword)
            ));
        }

        Result<VerifiedCredentials> verified = await accounts.VerifyCredentialsAsync(
            email,
            password,
            context.DeviceKey,
            context.ClientInfo,
            cancellationToken
        );
        if (verified is not VerifiedCredentials credentials)
        {
            return ApiResult.Problem(AccountErrors.InvalidCredentials);
        }

        AccountProfile? profile = await signIn.SignInAsync(
            context,
            credentials.UserId,
            credentials.SecurityStamp,
            cancellationToken
        );
        if (profile is null)
        {
            return ApiResult.Problem(AccountErrors.InvalidCredentials);
        }

        return Results.Ok(AccountResponse.From(profile, demo.Enabled));
    }

    internal sealed record Request(string? Email, string? Password);
}
