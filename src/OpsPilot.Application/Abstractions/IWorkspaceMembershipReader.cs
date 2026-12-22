using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Abstractions;

public interface IWorkspaceMembershipReader
{
    Task<WorkspaceRole?> GetRoleAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);
}
