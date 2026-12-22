using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class IdempotencyStore : IIdempotencyStore
{
    private readonly OpsPilotDbContext _context;
    private readonly Dictionary<IdempotencyScope, IdempotencyRecord> _found = [];

    public IdempotencyStore(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public async Task<IdempotencyEntry?> FindAsync(IdempotencyScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);

        IdempotencyRecord? record = await this._context.IdempotencyRecords.SingleOrDefaultAsync(
            x => x.WorkspaceId == scope.WorkspaceId
                && x.UserId == scope.UserId
                && x.OperationName == scope.OperationName
                && x.IdempotencyKey == scope.Key,
            cancellationToken
        );
        if (record is null)
        {
            this._found.Remove(scope);
            return null;
        }

        this._found[scope] = record;
        return new IdempotencyEntry(record.RequestHash, record.ResourceId, record.ExpiresAt);
    }

    public void Add(IdempotencyScope scope, IdempotencyEntry entry, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(entry);

        this._context.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Id = Guid.CreateVersion7(createdAt),
            WorkspaceId = scope.WorkspaceId,
            UserId = scope.UserId,
            OperationName = scope.OperationName,
            IdempotencyKey = scope.Key,
            RequestHash = entry.RequestHash,
            ResourceId = entry.ResourceId,
            CreatedAt = createdAt,
            ExpiresAt = entry.ExpiresAt,
        });
    }

    public void Remove(IdempotencyScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (this._found.Remove(scope, out IdempotencyRecord? record))
        {
            this._context.IdempotencyRecords.Remove(record);
        }
    }

    public Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        return this._context.IdempotencyRecords.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
    }
}
