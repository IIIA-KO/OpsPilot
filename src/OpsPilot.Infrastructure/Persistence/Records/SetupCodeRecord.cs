namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class SetupCodeRecord
{
    public Guid Id { get; set; }

    public byte[] CodeHash { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
