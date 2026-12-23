using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Authentication;

internal sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    private const string CookieReplaced = "opspilot.cookie-replaced";

    private readonly ISessionStore _sessions;
    private readonly SessionCookieOptions _options;
    private readonly TimeProvider _timeProvider;

    public SessionCookieEvents(
        ISessionStore sessions,
        IOptions<AccountAccessOptions> options,
        TimeProvider timeProvider
    )
    {
        this._sessions = sessions;
        this._options = options.Value.Cookie;
        this._timeProvider = timeProvider;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        CancellationToken cancellationToken = context.HttpContext.RequestAborted;
        string? key = SessionTicket.Key(context.Properties);
        ActiveSession? session = key is null
            ? null
            : await this._sessions.FindActiveAsync(key, cancellationToken);
        if (session is null || !await this.TryRenewAsync(context.HttpContext, key!, session, cancellationToken))
        {
            context.RejectPrincipal();

            return;
        }

        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString()),
                new Claim(ClaimTypes.Sid, session.Id.ToString()),
            ],
            context.Scheme.Name
        )));
    }

    public override Task SigningIn(CookieSigningInContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.HttpContext.Items[CookieReplaced] = true;

        return Task.CompletedTask;
    }

    public override Task SigningOut(CookieSigningOutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.HttpContext.Items[CookieReplaced] = true;

        return Task.CompletedTask;
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context) =>
        Refuse(context, StatusCodes.Status401Unauthorized);

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context) =>
        Refuse(context, StatusCodes.Status403Forbidden);

    private static Task Refuse(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = status;

        return Task.CompletedTask;
    }

    private async Task<bool> TryRenewAsync(
        HttpContext context,
        string key,
        ActiveSession session,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        if (!this._options.SlidingExpiration
            || session.ExpiresAt >= session.AbsoluteExpiresAt
            || session.ExpiresAt - now >= this._options.IdleLifetime / 2)
        {
            return true;
        }

        if (await this._sessions.RenewAsync(key, now + this._options.IdleLifetime, cancellationToken) is not { } expiresAt)
        {
            return false;
        }

        context.Response.OnStarting(() => context.Items.ContainsKey(CookieReplaced)
            ? Task.CompletedTask
            : context.SignInSessionAsync(key, now, expiresAt));

        return true;
    }
}
