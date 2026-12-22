using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeMembershipReader : IWorkspaceMembershipReader
{
    private readonly Dictionary<(Guid WorkspaceId, Guid UserId), WorkspaceRole> _roles = [];

    public void Add(Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        this._roles[(workspaceId, userId)] = role;
    }

    public Task<WorkspaceRole?> GetRoleAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        return Task.FromResult<WorkspaceRole?>(
            this._roles.TryGetValue((workspaceId, userId), out WorkspaceRole role) ? role : null
        );
    }
}
