using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeAIProviderRepository : IAIProviderRepository
{
    private readonly List<AIProviderConnection> _items = [];

    public void Add(AIProviderConnection provider) => this._items.Add(provider);

    public async Task<AIProviderConnection?> GetAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken) =>
        await this.ReadCurrentAsync(workspaceId, providerId, cancellationToken) is { DeletedAt: null } provider ? provider : null;

    public Task<IReadOnlyList<AIProviderConnection>> ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AIProviderConnection>>(
            [.. this._items.Where(x => x.WorkspaceId == workspaceId && x.DeletedAt is null)]);

    public Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid exceptProviderId,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(this._items.Any(x =>
            x.WorkspaceId == workspaceId && x.Name == name && x.Id != exceptProviderId && x.DeletedAt is null));

    public Task<AIProviderConnection?> ReadCurrentAsync(
        Guid workspaceId,
        Guid providerId,
        CancellationToken cancellationToken
    ) => Task.FromResult(this._items.SingleOrDefault(x => x.WorkspaceId == workspaceId && x.Id == providerId));
}
