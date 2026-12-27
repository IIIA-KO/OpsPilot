using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeIntegrationRepository : IIntegrationRepository
{
    public List<Integration> Saved { get; } = [];

    public HashSet<Guid> Used { get; } = [];

    public void Add(Integration integration) => this.Saved.Add(integration);

    public void Remove(Integration integration) => this.Saved.Remove(integration);

    public Task<Integration?> GetAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken) =>
        Task.FromResult(this.Saved.SingleOrDefault(x => x.DeletedAt is null && x.WorkspaceId == workspaceId && x.Id == integrationId));

    public Task<IReadOnlyList<Integration>> ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Integration>>([.. this.Saved.Where(x => x.DeletedAt is null && x.WorkspaceId == workspaceId)]);

    public Task<IReadOnlyList<Integration>> ListSelectedAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> integrationIds,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<IReadOnlyList<Integration>>(
            [.. this.Saved.Where(x => x.WorkspaceId == workspaceId && integrationIds.Contains(x.Id))]
        );

    public Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid? exceptIntegrationId,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(this.Saved.Any(x =>
            x.DeletedAt is null && x.WorkspaceId == workspaceId && x.Name == name && x.Id != exceptIntegrationId));

    public Task<bool> IsUsedAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken) =>
        Task.FromResult(this.Used.Contains(integrationId));
}
