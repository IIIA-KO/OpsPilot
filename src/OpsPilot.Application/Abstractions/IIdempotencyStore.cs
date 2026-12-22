namespace OpsPilot.Application.Abstractions;

public sealed record IdempotencyScope(Guid WorkspaceId, Guid UserId, string OperationName, string Key);

public sealed record IdempotencyEntry(string RequestHash, Guid ResourceId, DateTimeOffset ExpiresAt);

public interface IIdempotencyStore
{
    Task<IdempotencyEntry?> FindAsync(IdempotencyScope scope, CancellationToken cancellationToken);

    void Add(IdempotencyScope scope, IdempotencyEntry entry, DateTimeOffset createdAt);

    void Remove(IdempotencyScope scope);

    Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
