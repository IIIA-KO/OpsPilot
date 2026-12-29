using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.AI.Tests.Evaluation;

// Answers what the model asks for with the lines of an incident, also those that the fixed collection does not see.
internal sealed class IncidentSources : IIntegrationRepository, ILogsProvider, ICredentialProtector
{
    private readonly Incident _incident;

    public IncidentSources(Incident incident) => this._incident = incident;

    public IntegrationProviderType ProviderType => IntegrationProviderType.Loki;

    public IntegrationCapabilities Capabilities => IntegrationCapabilities.Logs;

    public Task<IReadOnlyList<Integration>> ListSelectedAsync(
        Guid workspaceId, IReadOnlyCollection<Guid> integrationIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Integration>>([Incident.Loki]);

    public Task<Result<LogSignalResult>> CollectAsync(
        IntegrationConnection connection, SignalQuery query, int limit, CancellationToken cancellationToken)
    {
        LogEntry[] found =
        [
            .. this._incident.Errors.Concat(query.Signal == EvidenceSignal.Logs ? this._incident.Hidden : [])
                .Where(x => x.Labels["service"] == query.ServiceName
                    && x.Timestamp >= query.TimeRange.Start
                    && x.Timestamp <= query.TimeRange.End)
                .OrderBy(x => x.Timestamp),
        ];

        return Task.FromResult<Result<LogSignalResult>>(new LogSignalResult("logql", [.. found.Take(limit)], found.Length > limit));
    }

    void IIntegrationRepository.Add(Integration integration) => throw new NotSupportedException();

    void IIntegrationRepository.Remove(Integration integration) => throw new NotSupportedException();

    Task<Integration?> IIntegrationRepository.GetAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<Integration>> IIntegrationRepository.ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IIntegrationRepository.IsNameTakenAsync(
        Guid workspaceId, string name, Guid? exceptIntegrationId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<bool> IIntegrationRepository.IsUsedAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<Result> IIntegrationProvider.CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Result<ProtectedCredentials> ICredentialProtector.Protect(CredentialOwner owner, IntegrationCredentials credentials) =>
        throw new NotSupportedException();

    Result<IntegrationCredentials> ICredentialProtector.Unprotect(CredentialOwner owner, ProtectedCredentials credentials) =>
        throw new NotSupportedException();
}
