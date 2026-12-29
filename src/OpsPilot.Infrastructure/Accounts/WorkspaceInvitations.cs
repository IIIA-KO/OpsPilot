using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class WorkspaceInvitations : IWorkspaceInvitations
{
    private const int CleanupBatchSize = 1000;

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private readonly OpsPilotDbContext _context;
    private readonly AccountWriter _accounts;
    private readonly MembershipWriter _memberships;
    private readonly IWorkspaceMembershipReader _roles;
    private readonly IAuditWriter _audit;
    private readonly ILookupNormalizer _normalizer;
    private readonly TimeProvider _timeProvider;

    public WorkspaceInvitations(
        OpsPilotDbContext context,
        AccountWriter accounts,
        MembershipWriter memberships,
        IWorkspaceMembershipReader roles,
        IAuditWriter audit,
        ILookupNormalizer normalizer,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._accounts = accounts;
        this._memberships = memberships;
        this._roles = roles;
        this._audit = audit;
        this._normalizer = normalizer;
        this._timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<WorkspaceInvitation>> ListAsync(
        Guid workspaceId,
        CancellationToken cancellationToken
    ) =>
        await (
            from invitation in this.Usable()
            join inviter in this._context.Users on invitation.InvitedByUserId equals inviter.Id
            where invitation.WorkspaceId == workspaceId
            orderby invitation.CreatedAt descending, invitation.Id descending
            select new WorkspaceInvitation(
                invitation.Id,
                invitation.Email,
                invitation.Role,
                inviter.DisplayName,
                invitation.CreatedAt,
                invitation.ExpiresAt
            )
        ).ToListAsync(cancellationToken);

    public async Task<Result<IssuedInvitation>> CreateAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid actorSessionId,
        string email,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(email);

        string address = email.Trim();
        if (!AccountWriter.IsStorable(address, AccountLimits.EmailMaxLength)
            || !new EmailAddressAttribute().IsValid(address))
        {
            return InvitationErrors.InvalidEmail;
        }

        string normalized = this._normalizer.NormalizeEmail(address)!;
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        // Disabling the inviter or resetting their password ends their sessions and must not miss this invitation.
        await this._accounts.LockAsync(actorUserId, cancellationToken);
        if (!await this._context.UserSessions.AnyAsync(
                x => x.Id == actorSessionId && x.UserId == actorUserId,
                cancellationToken
            ))
        {
            return AccountErrors.InvalidCredentials;
        }

        Result<WorkspaceRole> locked = await this.LockAsync(workspaceId, actorUserId, cancellationToken);
        if (locked is not WorkspaceRole actor)
        {
            return (Error)locked.Value!;
        }

        if (role == WorkspaceRole.Owner || !WorkspaceRoles.CanManage(actor, role))
        {
            return InvitationErrors.OwnerRole;
        }

        bool isMember = await this._context.Memberships.AnyAsync(
            x => x.WorkspaceId == workspaceId
                && this._context.Users.Any(y => y.Id == x.UserId && y.NormalizedEmail == normalized),
            cancellationToken
        );
        if (isMember)
        {
            return WorkspaceErrors.AlreadyMember;
        }

        int replaced = await this._context.Invitations
            .Where(x => x.WorkspaceId == workspaceId && x.NormalizedEmail == normalized)
            .ExecuteDeleteAsync(cancellationToken);
        if (await this.Usable().CountAsync(x => x.WorkspaceId == workspaceId, cancellationToken)
            >= WorkspaceLimits.MaximumOpenInvitations)
        {
            return InvitationErrors.TooMany;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        string code = SetupCodes.New();
        var invitation = new InvitationRecord
        {
            Id = Guid.CreateVersion7(now),
            WorkspaceId = workspaceId,
            Email = address,
            NormalizedEmail = normalized,
            Role = role,
            CodeHash = SetupCodes.Hash(code),
            InvitedByUserId = actorUserId,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };
        this._context.Invitations.Add(invitation);
        this.Audit("WorkspaceInvitation.Created", invitation, actorUserId, replaced > 0);
        string invitedBy = await this._context.Users
            .Where(x => x.Id == actorUserId)
            .Select(x => x.DisplayName)
            .SingleAsync(cancellationToken);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new IssuedInvitation
        {
            Invitation = new WorkspaceInvitation(
                invitation.Id,
                invitation.Email,
                invitation.Role,
                invitedBy,
                invitation.CreatedAt,
                invitation.ExpiresAt
            ),
            Code = code,
        };
    }

    public async Task<Result> RevokeAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid invitationId,
        CancellationToken cancellationToken
    )
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<WorkspaceRole> locked = await this.LockAsync(workspaceId, actorUserId, cancellationToken);
        if (locked is Error error)
        {
            return error;
        }

        InvitationRecord? invitation = await this._context.Invitations.AsNoTracking()
            .SingleOrDefaultAsync(x => x.WorkspaceId == workspaceId && x.Id == invitationId, cancellationToken);
        if (invitation is null || !await this.DeleteAsync(invitationId, cancellationToken))
        {
            return InvitationErrors.NotFound;
        }

        this.Audit("WorkspaceInvitation.Revoked", invitation, actorUserId);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Success();
    }

    public async Task<Result<InvitationPreview>> PreviewAsync(string code, CancellationToken cancellationToken)
    {
        InvitationPreview? preview = await (
            from invitation in this.Usable(code)
            join workspace in this._context.Workspaces on invitation.WorkspaceId equals workspace.Id
            join inviter in this._context.Users on invitation.InvitedByUserId equals inviter.Id
            select new InvitationPreview(
                workspace.Name,
                invitation.Email,
                invitation.Role,
                inviter.DisplayName,
                invitation.ExpiresAt
            )
        ).SingleOrDefaultAsync(cancellationToken);

        return preview is null ? InvitationErrors.Invalid : preview;
    }

    public async Task<Result<ProvisionedAccount>> RegisterAsync(
        string code,
        string displayName,
        string password,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        // Before the password is hashed, so that a wrong code costs little.
        string? email = await this.Usable(code).Select(x => x.Email).SingleOrDefaultAsync(cancellationToken);
        if (email is null)
        {
            return InvitationErrors.Invalid;
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<Guid> created = await this._accounts.CreateAsync(email, displayName, password, cancellationToken);
        if (created is not Guid userId)
        {
            return (Error)created.Value!;
        }

        this._audit.Add(new AuditEntry(AuditActorType.User, "Account.Created", AuditOutcome.Success)
        {
            ActorUserId = userId,
            ResourceType = "User",
            ResourceId = userId,
            Client = client,
        });

        return await this.JoinAsync(code, userId, client, transaction, cancellationToken);
    }

    public async Task<Result<ProvisionedAccount>> AcceptAsync(
        string code,
        Guid userId,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        await this._accounts.LockAsync(userId, cancellationToken);

        return await this.JoinAsync(code, userId, client, transaction, cancellationToken);
    }

    public Task<int> RemoveExpiredAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        return this._context.Invitations
            .Where(x => x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt)
            .Take(CleanupBatchSize)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<Result<ProvisionedAccount>> JoinAsync(
        string code,
        Guid userId,
        ClientInfo? client,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        Guid? found = await this.Usable(code)
            .Select(x => (Guid?)x.WorkspaceId)
            .SingleOrDefaultAsync(cancellationToken);
        // Read again under the lock: it may have been used, withdrawn or lost its inviter in the meantime.
        if (found is not { } workspaceId
            || !await this._memberships.LockWorkspaceAsync(workspaceId, cancellationToken)
            || await this.Usable(code).AsNoTracking().SingleOrDefaultAsync(cancellationToken) is not { } invitation)
        {
            return InvitationErrors.Invalid;
        }

        bool isInvited = await this._context.Users.AnyAsync(
            x => x.Id == userId && x.IsActive && x.NormalizedEmail == invitation.NormalizedEmail,
            cancellationToken
        );
        if (!isInvited)
        {
            return InvitationErrors.OtherAccount;
        }

        if (await this._memberships.FindAsync(workspaceId, userId, cancellationToken) is not null)
        {
            return WorkspaceErrors.AlreadyMember;
        }

        if (!await this.DeleteAsync(invitation.Id, cancellationToken))
        {
            return InvitationErrors.Invalid;
        }

        this._memberships.Add(
            userId,
            workspaceId,
            invitation.Role,
            MembershipActor.User(userId, client),
            invitation.InvitedByUserId
        );
        string slug = await this._context.Workspaces
            .Where(x => x.Id == workspaceId)
            .Select(x => x.Slug)
            .SingleAsync(cancellationToken);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ProvisionedAccount(userId, workspaceId, slug);
    }

    // The Worker deletes expired invitations without the lock of the workspace.
    private async Task<bool> DeleteAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await this._context.Invitations.Where(x => x.Id == invitationId).ExecuteDeleteAsync(cancellationToken) == 1;

    private async Task<Result<WorkspaceRole>> LockAsync(
        Guid workspaceId,
        Guid actorUserId,
        CancellationToken cancellationToken
    )
    {
        if (!await this._memberships.LockWorkspaceAsync(workspaceId, cancellationToken)
            || await this._roles.GetRoleAsync(workspaceId, actorUserId, cancellationToken) is not { } actor)
        {
            return WorkspaceErrors.NotFound;
        }

        return WorkspaceRoles.ManagesMembers(actor) ? actor : WorkspaceErrors.AccessDenied;
    }

    // An invitation stops working when its sender may no longer invite, so nobody returns through a link they kept.
    private IQueryable<InvitationRecord> Usable()
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        return this._context.Invitations
            .Where(x => x.ExpiresAt > now)
            .Where(x => this._context.Workspaces.Any(y => y.Id == x.WorkspaceId && y.IsActive))
            .Where(x => this._context.Memberships.Any(y =>
                y.WorkspaceId == x.WorkspaceId
                && y.UserId == x.InvitedByUserId
                && (y.Role == WorkspaceRole.Owner || y.Role == WorkspaceRole.Admin)
                && this._context.Users.Any(z => z.Id == y.UserId && z.IsActive)));
    }

    private IQueryable<InvitationRecord> Usable(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        byte[] hash = SetupCodes.Hash(code);

        return this.Usable().Where(x => x.CodeHash == hash);
    }

    private void Audit(string action, InvitationRecord invitation, Guid actorUserId, bool replaced = false)
    {
        Dictionary<string, string> metadata = new()
        {
            ["email"] = invitation.Email,
            ["role"] = invitation.Role.ToString(),
        };
        if (replaced)
        {
            metadata["replaced"] = "true";
        }

        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
        {
            WorkspaceId = invitation.WorkspaceId,
            ActorUserId = actorUserId,
            ResourceType = "WorkspaceInvitation",
            ResourceId = invitation.Id,
            Metadata = metadata,
        });
    }
}
