using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace OpsPilot.Api.Authentication;

internal sealed class DevelopmentAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Development";
    public const string UserHeader = "X-OpsPilot-Dev-User";

    private readonly DevelopmentAuthenticationOptions _developmentOptions;

    public DevelopmentAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IOptions<DevelopmentAuthenticationOptions> developmentOptions
    )
        : base(options, logger, encoder)
    {
        this._developmentOptions = developmentOptions.Value;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!this._developmentOptions.Enabled || !this.Request.Headers.TryGetValue(UserHeader, out StringValues header))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!Guid.TryParse(header, out Guid userId) || this._developmentOptions.Users.All(user => user.Id != userId))
        {
            return Task.FromResult(AuthenticateResult.Fail("Unknown development user."));
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], SchemeName);

        return Task.FromResult(
            AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName))
        );
    }
}
