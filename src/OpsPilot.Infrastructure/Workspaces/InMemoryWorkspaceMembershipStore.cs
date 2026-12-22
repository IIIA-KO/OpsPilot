using System.Collections.Concurrent;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Workspaces;

public sealed class InMemoryWorkspaceMembershipStore : IWorkspaceMembershipReader
{
    private readonly ConcurrentDictionary<(Guid WorkspaceId, Guid UserId), WorkspaceRole> _memberships = new();

    public void Add(Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        this._memberships[(workspaceId, userId)] = role;
    }

    public Task<WorkspaceRole?> GetRoleAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        return Task.FromResult<WorkspaceRole?>(
            this._memberships.TryGetValue((workspaceId, userId), out WorkspaceRole role) ? role : null
        );
    }
}
