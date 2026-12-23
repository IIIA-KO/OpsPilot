using Microsoft.AspNetCore.Antiforgery;
using OpsPilot.Api.Endpoints;

namespace OpsPilot.Api.Accounts;

internal sealed class GetAntiforgeryToken : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("auth/antiforgery", Handle)
            .AllowAnonymous()
            .WithTags(Tags.Authentication)
            .WithName("GetAntiforgeryToken")
            .WithSummary("Get the token to send in X-CSRF-TOKEN; fetch a new one after signing in or out.")
            .Produces<Response>();
    }

    private static IResult Handle(HttpContext context, IAntiforgery antiforgery) =>
        Results.Ok(new Response(antiforgery.GetAndStoreTokens(context).RequestToken!));

    internal sealed record Response(string Token);
}
