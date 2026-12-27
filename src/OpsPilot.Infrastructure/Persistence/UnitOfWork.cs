using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Configurations;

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
        || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            // Deleting an integration and starting an investigation with it at the same time. Any other missing row is a bug.
            or PostgresException { ConstraintName: InvestigationIntegrationConfiguration.IntegrationForeignKey };
}
