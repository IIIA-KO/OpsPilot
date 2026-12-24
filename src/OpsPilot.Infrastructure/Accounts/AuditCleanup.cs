using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class AuditCleanup : IAuditCleanup
{
    private const int BatchSize = 1000;

    private readonly OpsPilotDbContext _context;

    public AuditCleanup(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public Task<int> RemoveOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        return this._context.AuditEvents
            .Where(x => x.CreatedAt < cutoff)
            .OrderBy(x => x.CreatedAt)
            .Take(BatchSize)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
