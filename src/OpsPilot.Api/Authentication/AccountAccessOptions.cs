namespace OpsPilot.Api.Authentication;

internal sealed class AccountAccessOptions
{
    public const string SectionName = "Authentication";

    public bool RegistrationEnabled { get; init; }

    public SessionCookieOptions Cookie { get; init; } = new();
}

internal sealed class SessionCookieOptions
{
    public int ExpireMinutes { get; init; } = 60;

    public bool SlidingExpiration { get; init; } = true;

    public int AbsoluteExpirationHours { get; init; } = 12;

    public TimeSpan IdleLifetime => TimeSpan.FromMinutes(this.ExpireMinutes);

    public TimeSpan AbsoluteLifetime => TimeSpan.FromHours(this.AbsoluteExpirationHours);
}
