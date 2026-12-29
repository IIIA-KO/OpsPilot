using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class SetupCodeIssuer : ISetupCodeIssuer
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromHours(24);

    private readonly OpsPilotDbContext _context;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _timeProvider;

    public SetupCodeIssuer(OpsPilotDbContext context, IAuditWriter audit, TimeProvider timeProvider)
    {
        this._context = context;
        this._audit = audit;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<IssuedSetupCode>> CreateAsync(CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        await SetupLock.AcquireAsync(this._context, cancellationToken);
        if (await this._context.Workspaces.AnyAsync(cancellationToken))
        {
            return AccountErrors.SetupFinished;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var issued = new IssuedSetupCode { Code = SetupCodes.New(), ExpiresAt = now + CodeLifetime };
        await this._context.SetupCodes.ExecuteDeleteAsync(cancellationToken);
        this._context.SetupCodes.Add(new SetupCodeRecord
        {
            Id = Guid.CreateVersion7(now),
            CodeHash = SetupCodes.Hash(issued.Code),
            CreatedAt = now,
            ExpiresAt = issued.ExpiresAt,
        });
        this._audit.Add(new AuditEntry(AuditActorType.System, "Setup.CodeCreated", AuditOutcome.Success));
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return issued;
    }
}
