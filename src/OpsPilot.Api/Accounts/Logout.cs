using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Demo;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed class Logout : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("auth/logout", HandleAsync)
            .AllowInDemo()
            .WithTags(Tags.Authentication)
            .WithName("Logout")
            .WithSummary("End the current session.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        ISessionStore sessions,
        CancellationToken cancellationToken
    )
    {
        await sessions.SignOutAsync((await context.GetSessionKeyAsync())!, context.ClientInfo, cancellationToken);
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.NoContent();
    }
}
