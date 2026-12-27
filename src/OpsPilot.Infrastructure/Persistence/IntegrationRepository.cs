using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class IntegrationRepository : IIntegrationRepository
{
    private readonly OpsPilotDbContext _context;

    public IntegrationRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public void Add(Integration integration)
    {
        this._context.Integrations.Add(integration);
    }

    public void Remove(Integration integration)
    {
        this._context.Integrations.Remove(integration);
    }

    public Task<Integration?> GetAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken)
    {
        return this.InWorkspace(workspaceId).SingleOrDefaultAsync(x => x.Id == integrationId, cancellationToken);
    }

    public async Task<IReadOnlyList<Integration>> ListAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await this.InWorkspace(workspaceId)
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Integration>> ListSelectedAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> integrationIds,
        CancellationToken cancellationToken
    )
    {
        return await this._context.Integrations
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && integrationIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid? exceptIntegrationId,
        CancellationToken cancellationToken
    )
    {
        return this.InWorkspace(workspaceId).AnyAsync(
            x => x.Name == name && x.Id != exceptIntegrationId,
            cancellationToken
        );
    }

    public Task<bool> IsUsedAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken)
    {
        return this._context.Set<InvestigationIntegration>().AnyAsync(
            x => x.WorkspaceId == workspaceId && x.IntegrationId == integrationId,
            cancellationToken
        );
    }

    private IQueryable<Integration> InWorkspace(Guid workspaceId) =>
        this._context.Integrations.Where(x => x.WorkspaceId == workspaceId && x.DeletedAt == null);
}
