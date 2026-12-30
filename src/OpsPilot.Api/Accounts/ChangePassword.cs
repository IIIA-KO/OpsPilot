using System.Security.Claims;
using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;

namespace OpsPilot.Api.Accounts;

internal sealed class ChangePassword : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/change-password", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.PasswordChangePolicy)
            .WithTags(Tags.Authentication)
            .WithName("ChangePassword")
            .WithSummary("Change the password and end the user's other sessions.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Request request,
        HttpContext context,
        ICurrentUser currentUser,
        IAccountService accounts,
        TimeProvider timeProvider,
        CancellationToken cancellationToken
    )
    {
        string? current = AccountRequests.Present(request.CurrentPassword, AccountLimits.PasswordMaxLength);
        string? replacement = AccountRequests.Present(request.NewPassword, AccountLimits.PasswordMaxLength);
        if (current is null || replacement is null)
        {
            return ApiResult.Problem(new ValidationError([AccountErrors.InvalidPassword]));
        }

        Result<IssuedSession> result = await accounts.ChangePasswordAsync(
            currentUser.UserId,
            current,
            replacement,
            Guid.Parse(context.User.FindFirstValue(ClaimTypes.Sid)!),
            context.ClientInfo,
            cancellationToken
        );
        if (result is IssuedSession session)
        {
            await context.SignInSessionAsync(session.Key, timeProvider.GetUtcNow(), session.ExpiresAt);
            context.RememberDevice(session.Device!);

            return Results.NoContent();
        }

        var error = (Error)result.Value!;

        // The service answers this only when the session or the account ended meanwhile.
        return error.Code == AccountErrors.InvalidCredentials.Code ? Results.Unauthorized() : ApiResult.Problem(error);
    }

    internal sealed record Request(string? CurrentPassword, string? NewPassword);
}
