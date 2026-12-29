using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class WorkspaceMembers : IWorkspaceMembers
{
    private readonly OpsPilotDbContext _context;
    private readonly AccountWriter _accounts;
    private readonly MembershipWriter _memberships;
    private readonly IWorkspaceMembershipReader _roles;

    public WorkspaceMembers(
        OpsPilotDbContext context,
        AccountWriter accounts,
        MembershipWriter memberships,
        IWorkspaceMembershipReader roles
    )
    {
        this._context = context;
        this._accounts = accounts;
        this._memberships = memberships;
        this._roles = roles;
    }

    public async Task<PagedResult<WorkspaceMember>> ListAsync(
        Guid workspaceId,
        PageRequest page,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(page);

        IQueryable<MembershipRecord> memberships = this._context.Memberships.Where(x => x.WorkspaceId == workspaceId);
        int totalCount = await memberships.CountAsync(cancellationToken);
        List<WorkspaceMember> items = await (
            from membership in memberships
            join user in this._context.Users on membership.UserId equals user.Id
            orderby user.DisplayName, user.Id
            select new WorkspaceMember(
                user.Id,
                user.DisplayName,
                user.Email!,
                membership.Role,
                user.IsActive,
                membership.CreatedAt
            )
        ).Skip(page.Skip(totalCount)).Take(page.PageSize).ToListAsync(cancellationToken);

        return new PagedResult<WorkspaceMember>(items, page.Page, page.PageSize, totalCount);
    }

    public async Task<Result<WorkspaceMember>> ChangeRoleAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid userId,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<MembershipRecord> located =
            await this.LockAsync(workspaceId, actorUserId, userId, role, cancellationToken);
        if (located is not MembershipRecord membership)
        {
            return (Error)located.Value!;
        }

        Result changed = await this._memberships.ChangeRoleAsync(
            membership,
            role,
            MembershipActor.User(actorUserId),
            cancellationToken
        );
        if (changed is Error error)
        {
            return error;
        }

        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        UserRecord user = await this._context.Users.AsNoTracking().SingleAsync(x => x.Id == userId, cancellationToken);

        return new WorkspaceMember(
            user.Id,
            user.DisplayName,
            user.Email!,
            membership.Role,
            user.IsActive,
            membership.CreatedAt
        );
    }

    public async Task<Result> RemoveAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<MembershipRecord> located =
            await this.LockAsync(workspaceId, actorUserId, userId, null, cancellationToken);
        if (located is not MembershipRecord membership)
        {
            return (Error)located.Value!;
        }

        Result removed =
            await this._memberships.RemoveAsync(membership, MembershipActor.User(actorUserId), cancellationToken);
        if (removed is Error error)
        {
            return error;
        }

        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Success();
    }

    private async Task<Result<MembershipRecord>> LockAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid userId,
        WorkspaceRole? newRole,
        CancellationToken cancellationToken
    )
    {
        await this._accounts.LockAsync(userId, cancellationToken);
        if (!await this._memberships.LockWorkspaceAsync(workspaceId, cancellationToken)
            || await this._roles.GetRoleAsync(workspaceId, actorUserId, cancellationToken) is not { } actor)
        {
            return WorkspaceErrors.NotFound;
        }

        if (!WorkspaceRoles.ManagesMembers(actor))
        {
            return WorkspaceErrors.AccessDenied;
        }

        if (await this._memberships.FindAsync(workspaceId, userId, cancellationToken) is not { } membership)
        {
            return WorkspaceErrors.MemberNotFound;
        }

        return WorkspaceRoles.CanManage(actor, membership.Role)
            && WorkspaceRoles.CanManage(actor, newRole ?? membership.Role)
                ? membership
                : WorkspaceErrors.OwnerRequired;
    }
}
