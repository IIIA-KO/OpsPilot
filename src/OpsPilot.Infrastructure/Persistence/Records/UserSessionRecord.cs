namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class UserSessionRecord
{
    public Guid Id { get; set; }

    public byte[] KeyHash { get; set; } = [];

    public Guid UserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset AbsoluteExpiresAt { get; set; }

    public int FailedPasswordChecks { get; set; }
}
