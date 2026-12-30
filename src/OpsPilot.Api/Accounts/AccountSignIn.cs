using Microsoft.Extensions.Options;
using OpsPilot.Api.Authentication;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed class AccountSignIn
{
    private readonly ISessionStore _sessions;
    private readonly IAccountService _accounts;
    private readonly SessionCookieOptions _cookie;
    private readonly TimeProvider _timeProvider;

    public AccountSignIn(
        ISessionStore sessions,
        IAccountService accounts,
        IOptions<AccountAccessOptions> options,
        TimeProvider timeProvider
    )
    {
        this._sessions = sessions;
        this._accounts = accounts;
        this._cookie = options.Value.Cookie;
        this._timeProvider = timeProvider;
    }

    // Null when the account changed since it was checked.
    public async Task<AccountProfile?> SignInAsync(
        HttpContext context,
        Guid userId,
        string securityStamp,
        CancellationToken cancellationToken,
        bool rememberDevice = true
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        IssuedSession? session = await this._sessions.SignInAsync(
            new NewSession(userId, securityStamp, now + this._cookie.IdleLifetime, now + this._cookie.AbsoluteLifetime)
            {
                DeviceKey = context.DeviceKey,
                RememberDevice = rememberDevice,
            },
            await context.GetSessionKeyAsync(),
            context.ClientInfo,
            cancellationToken
        );
        if (session is null)
        {
            return null;
        }

        AccountProfile? profile = await this._accounts.GetProfileAsync(userId, cancellationToken);
        if (profile is null)
        {
            return null;
        }

        await context.SignInSessionAsync(session.Key, now, session.ExpiresAt);
        if (session.Device is { } device)
        {
            context.RememberDevice(device);
        }

        return profile;
    }
}
