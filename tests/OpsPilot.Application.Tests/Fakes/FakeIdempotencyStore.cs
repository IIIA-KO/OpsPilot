using OpsPilot.Application.Abstractions;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeIdempotencyStore : IIdempotencyStore
{
    public Dictionary<IdempotencyScope, IdempotencyEntry> Entries { get; } = [];

    public Task<IdempotencyEntry?> FindAsync(IdempotencyScope scope, CancellationToken cancellationToken)
    {
        return Task.FromResult(this.Entries.GetValueOrDefault(scope));
    }

    public void Add(IdempotencyScope scope, IdempotencyEntry entry, DateTimeOffset createdAt)
    {
        this.Entries.Add(scope, entry);
    }

    public void Remove(IdempotencyScope scope)
    {
        this.Entries.Remove(scope);
    }

    public Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        return Task.FromResult(0);
    }
}
