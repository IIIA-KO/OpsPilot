using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Demo;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Accounts;

internal sealed class DemoSignIn : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        if (!app.IsDemo)
        {
            return;
        }

        app.MapPost("auth/demo", HandleAsync)
            .AllowAnonymous()
            .AllowInDemo()
            .RequireRateLimiting(RateLimitingExtensions.AnonymousAuthenticationPolicy)
            .WithTags(Tags.Authentication)
            .WithName("DemoSignIn")
            .WithSummary("Sign in as the shared visitor of the public demo.")
            .Produces<AccountResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IDemoStore store,
        AccountSignIn signIn,
        CancellationToken cancellationToken
    )
    {
        DemoSignInAccount? visitor = await store.FindVisitorAsync(cancellationToken);
        AccountProfile? profile = visitor is null
            ? null
            : await signIn.SignInAsync(
                context,
                visitor.UserId,
                visitor.SecurityStamp,
                cancellationToken,
                rememberDevice: false
            );

        return profile is null
            ? ApiResult.Problem(DemoErrors.NotPrepared)
            : Results.Ok(AccountResponse.From(profile, demo: true));
    }
}
