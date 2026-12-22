using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class WorkspaceMembershipReader : IWorkspaceMembershipReader
{
    private readonly OpsPilotDbContext _context;

    public WorkspaceMembershipReader(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public Task<WorkspaceRole?> GetRoleAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        return this._context.Memberships
            .Where(membership => membership.WorkspaceId == workspaceId && membership.UserId == userId)
            .Where(membership => this._context.Workspaces.Any(x => x.Id == membership.WorkspaceId && x.IsActive))
            .Where(membership => this._context.Users.Any(x => x.Id == membership.UserId && x.IsActive))
            .Select(membership => (WorkspaceRole?)membership.Role)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
