using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed record MembershipActor(AuditActorType Type, Guid? UserId = null, ClientInfo? Client = null)
{
    public static readonly MembershipActor System = new(AuditActorType.System);

    public static MembershipActor User(Guid userId, ClientInfo? client = null) => new(AuditActorType.User, userId, client);
}

// Stages the change and its audit row. The caller holds the workspace lock, saves and commits.
internal sealed class MembershipWriter
{
    private readonly OpsPilotDbContext _context;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _timeProvider;

    public MembershipWriter(OpsPilotDbContext context, IAuditWriter audit, TimeProvider timeProvider)
    {
        this._context = context;
        this._audit = audit;
        this._timeProvider = timeProvider;
    }

    // Lock the account first when both are needed: disabling an account locks in that order.
    public async Task<bool> LockWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        List<Guid> locked = await this._context.Database
            .SqlQuery<Guid>(
                $"""
                SELECT id AS "Value" FROM workspaces
                WHERE id = {workspaceId} AND is_active
                FOR NO KEY UPDATE
                """
            )
            .ToListAsync(cancellationToken);

        return locked.Count == 1;
    }

    public Task<MembershipRecord?> FindAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken) =>
        this._context.Memberships
            .SingleOrDefaultAsync(x => x.WorkspaceId == workspaceId && x.UserId == userId, cancellationToken);

    public void Add(Guid userId, Guid workspaceId, WorkspaceRole role, MembershipActor actor, Guid? invitedBy = null)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var membership = new MembershipRecord
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            WorkspaceId = workspaceId,
            Role = role,
            CreatedAt = now,
        };
        this._context.Memberships.Add(membership);
        Dictionary<string, string> metadata = new() { ["role"] = role.ToString() };
        if (invitedBy is { } inviter)
        {
            metadata["invitedBy"] = inviter.ToString();
        }

        this.Audit("WorkspaceMembership.Created", membership, actor, metadata);
    }

    public async Task<Result> ChangeRoleAsync(
        MembershipRecord membership,
        WorkspaceRole role,
        MembershipActor actor,
        CancellationToken cancellationToken
    )
    {
        if (membership.Role == role)
        {
            return new Success();
        }

        if (await this.IsLastOwnerAsync(membership, cancellationToken))
        {
            return AccountErrors.LastOwner;
        }

        this.Audit(
            "WorkspaceMembership.RoleChanged",
            membership,
            actor,
            new() { ["previousRole"] = membership.Role.ToString(), ["role"] = role.ToString() }
        );
        membership.Role = role;
        if (!WorkspaceRoles.ManagesMembers(role))
        {
            await this.DeleteInvitationsAsync(membership, cancellationToken);
        }

        return new Success();
    }

    public async Task<Result> RemoveAsync(
        MembershipRecord membership,
        MembershipActor actor,
        CancellationToken cancellationToken
    )
    {
        if (await this.IsLastOwnerAsync(membership, cancellationToken))
        {
            return AccountErrors.LastOwner;
        }

        this.Audit("WorkspaceMembership.Removed", membership, actor, new() { ["role"] = membership.Role.ToString() });
        this._context.Memberships.Remove(membership);
        await this.DeleteInvitationsAsync(membership, cancellationToken);
        await this._context.Invitations
            .Where(x => x.WorkspaceId == membership.WorkspaceId
                && this._context.Users.Any(y => y.Id == membership.UserId && y.NormalizedEmail == x.NormalizedEmail))
            .ExecuteDeleteAsync(cancellationToken);

        return new Success();
    }

    // Hiding them would not be enough: they would work again as soon as the person may invite again.
    private Task<int> DeleteInvitationsAsync(MembershipRecord inviter, CancellationToken cancellationToken) =>
        this._context.Invitations
            .Where(x => x.WorkspaceId == inviter.WorkspaceId && x.InvitedByUserId == inviter.UserId)
            .ExecuteDeleteAsync(cancellationToken);

    private async Task<bool> IsLastOwnerAsync(MembershipRecord membership, CancellationToken cancellationToken)
    {
        if (membership.Role != WorkspaceRole.Owner)
        {
            return false;
        }

        List<Guid> owners = await (
            from other in this._context.Memberships
            join user in this._context.Users on other.UserId equals user.Id
            where other.WorkspaceId == membership.WorkspaceId && other.Role == WorkspaceRole.Owner && user.IsActive
            select user.Id
        ).ToListAsync(cancellationToken);

        return owners is [Guid only] && only == membership.UserId;
    }

    private void Audit(
        string action,
        MembershipRecord membership,
        MembershipActor actor,
        Dictionary<string, string> metadata
    )
    {
        metadata["userId"] = membership.UserId.ToString();
        this._audit.Add(new AuditEntry(actor.Type, action, AuditOutcome.Success)
        {
            WorkspaceId = membership.WorkspaceId,
            ActorUserId = actor.UserId,
            ResourceType = "WorkspaceMembership",
            ResourceId = membership.Id,
            Metadata = metadata,
            Client = actor.Client,
        });
    }
}
