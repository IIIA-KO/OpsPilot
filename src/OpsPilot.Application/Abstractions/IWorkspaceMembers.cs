using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Abstractions;

public sealed record WorkspaceMember(
    Guid UserId,
    string DisplayName,
    string Email,
    WorkspaceRole Role,
    bool IsActive,
    DateTimeOffset JoinedAt
);

// The changes check the actor's role again under the lock, because it can change after the first check.
public interface IWorkspaceMembers
{
    Task<PagedResult<WorkspaceMember>> ListAsync(Guid workspaceId, PageRequest page, CancellationToken cancellationToken);

    Task<Result<WorkspaceMember>> ChangeRoleAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid userId,
        WorkspaceRole role,
        CancellationToken cancellationToken
    );

    Task<Result> RemoveAsync(Guid workspaceId, Guid actorUserId, Guid userId, CancellationToken cancellationToken);
}
