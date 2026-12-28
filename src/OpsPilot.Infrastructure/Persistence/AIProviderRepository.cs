using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class AIProviderRepository : IAIProviderRepository
{
    private readonly OpsPilotDbContext _context;

    public AIProviderRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public void Add(AIProviderConnection provider)
    {
        this._context.AIProviders.Add(provider);
    }

    public Task<AIProviderConnection?> GetAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken)
    {
        return this.InWorkspace(workspaceId).SingleOrDefaultAsync(x => x.Id == providerId, cancellationToken);
    }

    public async Task<IReadOnlyList<AIProviderConnection>> ListAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await this.InWorkspace(workspaceId)
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid exceptProviderId,
        CancellationToken cancellationToken
    )
    {
        return this.InWorkspace(workspaceId).AnyAsync(x => x.Name == name && x.Id != exceptProviderId, cancellationToken);
    }

    // Untracked: a tracked query returns the values that this context loaded before.
    public Task<AIProviderConnection?> ReadCurrentAsync(
        Guid workspaceId,
        Guid providerId,
        CancellationToken cancellationToken
    )
    {
        return this._context.AIProviders
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.WorkspaceId == workspaceId && x.Id == providerId, cancellationToken);
    }

    private IQueryable<AIProviderConnection> InWorkspace(Guid workspaceId) =>
        this._context.AIProviders.Where(x => x.WorkspaceId == workspaceId && x.DeletedAt == null);
}
