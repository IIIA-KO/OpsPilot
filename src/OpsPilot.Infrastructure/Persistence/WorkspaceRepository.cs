using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class WorkspaceRepository : IWorkspaceRepository
{
    private readonly OpsPilotDbContext _context;
    private readonly TimeProvider _timeProvider;

    public WorkspaceRepository(OpsPilotDbContext context, TimeProvider timeProvider)
    {
        this._context = context;
        this._timeProvider = timeProvider;
    }

    public Task<WorkspaceDetails?> GetAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        this._context.Workspaces
            .Where(x => x.Id == workspaceId)
            .Select(x => new WorkspaceDetails(x.Id, x.Name, x.Slug, x.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task RenameAsync(Guid workspaceId, string name, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace =
            await this._context.Workspaces.SingleAsync(x => x.Id == workspaceId, cancellationToken);
        workspace.Name = name;
        workspace.UpdatedAt = this._timeProvider.GetUtcNow();
    }
}
