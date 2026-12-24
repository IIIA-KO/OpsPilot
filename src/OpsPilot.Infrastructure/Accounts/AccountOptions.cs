namespace OpsPilot.Infrastructure.Accounts;

public sealed class AccountPasswordOptions
{
    public const string SectionName = "Authentication:Password";

    public int RequiredLength { get; set; } = 12;

    public bool IsValid => this.RequiredLength is >= 8 and <= 128;
}

public sealed class AccountLockoutOptions
{
    public const string SectionName = "Authentication:Lockout";

    public int MaxFailedAccessAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;

    public int KnownDeviceDays { get; set; } = 90;

    public TimeSpan KnownDeviceLifetime => TimeSpan.FromDays(this.KnownDeviceDays);

    public bool IsValid =>
        this.MaxFailedAccessAttempts is >= 1 and <= 100
        && this.LockoutMinutes is >= 1 and <= 1440
        && this.KnownDeviceDays is >= 1 and <= 365;
}
