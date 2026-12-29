using System.Collections.Concurrent;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Infrastructure.Tests;

internal sealed class FakeTelemetry : ICredentialProtector
{
    public FakeTelemetry()
    {
        this.Metrics = new MetricsProvider(this);
        this.Logs = new LogsProvider(this);
    }

    public bool IsUsed { get; set; }

    public IMetricsProvider Metrics { get; }

    public ILogsProvider Logs { get; }

    // Returns null to answer the query, or the error that the source gives.
    public Func<EvidenceSignal, CancellationToken, Task<Error?>> Answer { get; set; } =
        (_, _) => Task.FromResult<Error?>(null);

    public ConcurrentQueue<EvidenceSignal> Queries { get; } = new();

    public ConcurrentQueue<SignalQuery> Asked { get; } = new();

    // Null for a query keeps the usual line.
    public Func<SignalQuery, IReadOnlyList<LogEntry>?>? Lines { get; set; }

    public EvidenceSignal[] TakeQueries()
    {
        EvidenceSignal[] queries = [.. this.Queries.Order()];
        this.Queries.Clear();

        return queries;
    }

    public Result<ProtectedCredentials> Protect(CredentialOwner owner, IntegrationCredentials credentials) =>
        throw new NotSupportedException();

    public Result<IntegrationCredentials> Unprotect(CredentialOwner owner, ProtectedCredentials credentials) =>
        ProviderErrors.CredentialsUnavailable;

    private Task<Error?> AskAsync(SignalQuery query, CancellationToken cancellationToken)
    {
        this.Queries.Enqueue(query.Signal);
        this.Asked.Enqueue(query);

        return this.Answer(query.Signal, cancellationToken);
    }

    private sealed class MetricsProvider(FakeTelemetry owner) : IMetricsProvider
    {
        public IntegrationProviderType ProviderType => IntegrationProviderType.Prometheus;

        public IntegrationCapabilities Capabilities => IntegrationCapabilities.Metrics;

        public Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<Result<MetricSignalResult>> CollectAsync(
            IntegrationConnection connection,
            SignalQuery query,
            CancellationToken cancellationToken
        ) =>
            await owner.AskAsync(query, cancellationToken) is { } error
                ? error
                : new MetricSignalResult(
                    "promql",
                    "requests/second",
                    TimeSpan.FromSeconds(30),
                    [new MetricSeries("http_requests_total", new Dictionary<string, string> { ["service"] = "api" }, [new MetricSample(query.TimeRange.Start, 1)])],
                    false
                );
    }

    private sealed class LogsProvider(FakeTelemetry owner) : ILogsProvider
    {
        public IntegrationProviderType ProviderType => IntegrationProviderType.Loki;

        public IntegrationCapabilities Capabilities => IntegrationCapabilities.Logs;

        public Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<Result<LogSignalResult>> CollectAsync(
            IntegrationConnection connection,
            SignalQuery query,
            int limit,
            CancellationToken cancellationToken
        )
        {
            if (await owner.AskAsync(query, cancellationToken) is { } error)
            {
                return error;
            }

            IReadOnlyList<LogEntry> lines = owner.Lines?.Invoke(query)
                ?? [new LogEntry(query.TimeRange.Start, "login failed, password=hunter2", new Dictionary<string, string> { ["service"] = "api" })];

            return new LogSignalResult("logql", [.. lines.Take(limit)], lines.Count > limit);
        }
    }
}
