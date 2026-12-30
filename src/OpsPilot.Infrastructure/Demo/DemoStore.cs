using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Demo;

internal sealed class DemoStore : IDemoStore
{
    private const int CleanupBatchSize = 50;

    private readonly OpsPilotDbContext _context;
    private readonly ILookupNormalizer _normalizer;

    public DemoStore(OpsPilotDbContext context, ILookupNormalizer normalizer)
    {
        this._context = context;
        this._normalizer = normalizer;
    }

    public Task<bool> IsDemoWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        this.DemoWorkspaces().AnyAsync(x => x.Id == workspaceId, cancellationToken);

    public async Task<DemoSignInAccount?> FindVisitorAsync(CancellationToken cancellationToken)
    {
        UserRecord? visitor = await this.FindUserAsync(DemoIdentity.VisitorEmail, cancellationToken);

        return visitor is not null
            && await this.HasOnlyMembershipAsync(visitor.Id, WorkspaceRole.Member, cancellationToken) is not null
                ? new DemoSignInAccount(visitor.Id, visitor.SecurityStamp!)
                : null;
    }

    public async Task<DemoWorkspaceOwner?> FindOperatorAsync(CancellationToken cancellationToken)
    {
        UserRecord? owner = await this.FindUserAsync(DemoIdentity.OperatorEmail, cancellationToken);

        return owner is not null
            && await this.HasOnlyMembershipAsync(owner.Id, WorkspaceRole.Owner, cancellationToken) is { } workspaceId
                ? new DemoWorkspaceOwner(workspaceId, owner.Id)
                : null;
    }

    public Task<int> CountCreatedInvestigationsAsync(
        Guid workspaceId,
        DateTimeOffset since,
        CancellationToken cancellationToken
    )
    {
        // Audit events, because the cleanup deletes investigations.
        return this._context.AuditEvents.CountAsync(
            x => x.WorkspaceId == workspaceId && x.Action == "Investigation.Created" && x.CreatedAt > since,
            cancellationToken
        );
    }

    public async Task<T> ExclusivelyAsync<T>(
        Func<Task<T>> work,
        Func<T, bool> commit,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(commit);

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        await SetupLock.AcquireAsync(this._context, cancellationToken);
        T result = await work();
        if (commit(result))
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    public async Task<int> RemoveInvestigationsAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        // The short name alone could belong to a real workspace where somebody turned on demo mode by mistake.
        if (await this.FindOperatorAsync(cancellationToken) is not { WorkspaceId: var workspaceId }
            || await this._context.Workspaces.AnyAsync(x => x.Id != workspaceId, cancellationToken))
        {
            return 0;
        }

        List<Guid> locked = await this._context.Database.SqlQuery<Guid>($"""
            SELECT i.id AS "Value"
            FROM investigations AS i
            WHERE i.workspace_id = {workspaceId}
                AND i.created_at < {createdBefore}
                AND NOT EXISTS (
                    SELECT 1 FROM background_jobs AS j
                    WHERE j.investigation_id = i.id AND j.status IN ('Pending', 'Processing'))
            ORDER BY i.created_at
            LIMIT {CleanupBatchSize}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (locked.Count == 0)
        {
            return 0;
        }

        // Looks again under the lock, because a job may have been queued since the first query began.
        Guid[] candidates = [.. locked];
        Guid[] ids = [.. await this._context.Database.SqlQuery<Guid>($"""
            SELECT i.id AS "Value"
            FROM investigations AS i
            WHERE i.id = ANY({candidates})
                AND NOT EXISTS (
                    SELECT 1 FROM background_jobs AS j
                    WHERE j.investigation_id = i.id AND j.status IN ('Pending', 'Processing'))
            """).ToListAsync(cancellationToken)];

        // In foreign key order.
        await this._context.Evidence
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.EvidenceRequests
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.EvidenceCollections
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.AnalysisRequests
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.AnalysisRuns
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.InvestigationResults
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.RcaDocuments
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.Jobs
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.Set<InvestigationIntegration>()
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await this._context.IdempotencyRecords
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.ResourceId))
            .ExecuteDeleteAsync(cancellationToken);
        int removed = await this._context.Investigations
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.Id))
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return removed;
    }

    private IQueryable<WorkspaceRecord> DemoWorkspaces() =>
        this._context.Workspaces.Where(x => x.Slug == DemoIdentity.WorkspaceSlug && x.IsActive);

    private Task<UserRecord?> FindUserAsync(string email, CancellationToken cancellationToken)
    {
        string normalized = this._normalizer.NormalizeEmail(email)!;

        return this._context.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.NormalizedEmail == normalized && x.IsActive, cancellationToken);
    }

    private async Task<Guid?> HasOnlyMembershipAsync(
        Guid userId,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        List<MembershipRecord> memberships = await this._context.Memberships
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Take(2)
            .ToListAsync(cancellationToken);

        return memberships is [{ } only]
            && only.Role == role
            && await this.IsDemoWorkspaceAsync(only.WorkspaceId, cancellationToken)
                ? only.WorkspaceId
                : null;
    }
}
