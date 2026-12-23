using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed class GetCurrentUser : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("auth/me", HandleAsync)
            .WithTags(Tags.Authentication)
            .WithName("GetCurrentUser")
            .WithSummary("Get the signed-in user and their workspaces.")
            .Produces<AccountResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> HandleAsync(
        ICurrentUser currentUser,
        IAccountService accounts,
        CancellationToken cancellationToken
    )
    {
        AccountProfile? profile = await accounts.GetProfileAsync(currentUser.UserId, cancellationToken);

        return profile is null ? Results.Unauthorized() : Results.Ok(AccountResponse.From(profile));
    }
}
