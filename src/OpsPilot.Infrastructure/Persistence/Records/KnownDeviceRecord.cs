namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class KnownDeviceRecord
{
    public Guid Id { get; set; }

    public byte[] KeyHash { get; set; } = [];

    public Guid UserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public int FailedPasswordChecks { get; set; }
}
