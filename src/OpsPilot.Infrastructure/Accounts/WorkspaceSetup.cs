using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class WorkspaceSetup : IWorkspaceSetup
{
    private readonly OpsPilotDbContext _context;
    private readonly AccountProvisioning _provisioning;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _timeProvider;

    public WorkspaceSetup(
        OpsPilotDbContext context,
        AccountProvisioning provisioning,
        IAuditWriter audit,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._provisioning = provisioning;
        this._audit = audit;
        this._timeProvider = timeProvider;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        !await this._context.Workspaces.AnyAsync(cancellationToken);

    public async Task<Result<ProvisionedAccount>> ClaimAsync(
        string code,
        NewOwner owner,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(code);

        byte[] hash = SetupCodes.Hash(code);
        // Checked before the lock as well, so that wrong codes do not queue up for it.
        if (!await this.IsUsableAsync(hash, cancellationToken))
        {
            return await this.RejectAsync(client, cancellationToken);
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        await SetupLock.AcquireAsync(this._context, cancellationToken);
        if (!await this.IsUsableAsync(hash, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);

            return await this.RejectAsync(client, cancellationToken);
        }

        Result<ProvisionedAccount> result = await this._provisioning.AddOwnerAsync(owner, cancellationToken);
        if (result is not ProvisionedAccount account)
        {
            return result;
        }

        this._audit.Add(new AuditEntry(AuditActorType.User, "Setup.Completed", AuditOutcome.Success)
        {
            ActorUserId = account.UserId,
            WorkspaceId = account.WorkspaceId,
            ResourceType = "Workspace",
            ResourceId = account.WorkspaceId,
            Client = client,
        });
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return account;
    }

    private async Task<bool> IsUsableAsync(byte[] hash, CancellationToken cancellationToken)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        return await this._context.SetupCodes.AnyAsync(x => x.CodeHash == hash && x.ExpiresAt > now, cancellationToken)
            && await this.IsAvailableAsync(cancellationToken);
    }

    private async Task<Error> RejectAsync(ClientInfo? client, CancellationToken cancellationToken)
    {
        this._audit.Add(new AuditEntry(AuditActorType.User, "Setup.CodeRejected", AuditOutcome.Failure)
        {
            Client = client,
        });
        await this._context.SaveChangesAsync(cancellationToken);

        return AccountErrors.InvalidSetupCode;
    }
}
