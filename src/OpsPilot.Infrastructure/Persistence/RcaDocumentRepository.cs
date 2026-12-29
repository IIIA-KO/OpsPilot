using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class RcaDocumentRepository : IRcaDocumentRepository
{
    private readonly OpsPilotDbContext _context;

    public RcaDocumentRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public void Add(RcaDocument document)
    {
        this._context.RcaDocuments.Add(document);
    }

    public Task<RcaDocument?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return this._context.RcaDocuments.FirstOrDefaultAsync(
            x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId,
            cancellationToken
        );
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken
    )
    {
        return await this._context.Users
            .AsNoTracking()
            .Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken);
    }
}
