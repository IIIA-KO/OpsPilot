using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly OpsPilotDbContext _context;

    public UnitOfWork(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await this._context.SaveChangesAsync(cancellationToken);
            return SaveOutcome.Saved;
        }
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            this._context.ChangeTracker.Clear();
            return SaveOutcome.Conflict;
        }
    }

    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
