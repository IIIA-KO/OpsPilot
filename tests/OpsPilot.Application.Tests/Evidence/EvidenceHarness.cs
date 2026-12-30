using Microsoft.Extensions.Logging.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Tests.Evidence;

internal sealed class EvidenceHarness : IMetricsProvider, ILogsProvider, IEvidenceRepository, IJobQueue, ICredentialProtector
{
    public static readonly DateTimeOffset Now = ApplicationHarness.Now;

    private readonly FakeIntegrationRepository _integrations = new();
    private readonly Investigation _investigation;
    private readonly SensitiveDataRedactor _redactor = new([]);

    public EvidenceHarness(int integrations = 1, string? serviceName = null)
    {
        var workspaceId = Guid.NewGuid();
        for (int i = 0; i < integrations; i++)
        {
            this._integrations.Add(Assert.IsType<Integration>(Integration.Create(
                workspaceId,
                $"Integration {i}",
                IntegrationProviderType.Prometheus,
                Assert.IsType<HttpEndpoint>(HttpEndpoint.Create("https://provider.test.invalid", IntegrationErrors.InvalidBaseUrl).Value),
                Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(null, null, 30, 120).Value),
                Now
            ).Value));
        }

        this._investigation = Assert.IsType<Investigation>(Investigation.Create(
            workspaceId,
            Guid.NewGuid(),
            "High latency, password=hunter2-secret",
            null,
            Now.AddHours(-1),
            Now.AddMinutes(1),
            [.. this._integrations.Saved.Select(x => x.Id)],
            TimeSpan.FromHours(24),
            Now,
            serviceName,
            "Customers wait, token=hunter2-secret"
        ).Value);
        Assert.IsType<Success>(this._investigation.StartEvidenceCollection(Now).Value);
    }

    public EvidenceOptions Options { get; init; } = new();

    public Func<SignalQuery, IReadOnlyList<MetricSeries>> Series { get; set; } = _ => [];

    public Func<int, IReadOnlyList<LogEntry>> Entries { get; set; } = _ => [];

    public List<SignalQuery> Queries { get; } = [];

    public List<EvidenceItem> Items { get; } = [];

    public List<EvidenceCollection> Collections { get; } = [];

    public IntegrationProviderType ProviderType => IntegrationProviderType.Prometheus;

    public IntegrationCapabilities Capabilities => IntegrationCapabilities.Metrics | IntegrationCapabilities.Logs;

    public InvestigationDetails Details => InvestigationDetails.FromInvestigation(this._investigation);

    public async Task CollectAsync()
    {
        var collector = new EvidenceCollector(
            this._integrations,
            this,
            this,
            new IntegrationConnector(this),
            new IntegrationProviderRegistry([this]),
            this._redactor,
            this.Options,
            new IntegrationLimits(),
            new JobOptions(),
            new FixedTimeProvider(Now),
            NullLogger<EvidenceCollector>.Instance
        );
        var job = new ClaimedJob(
            Guid.NewGuid(),
            JobType.RunInvestigation,
            this._investigation.WorkspaceId,
            this._investigation.Id,
            Guid.NewGuid(),
            "lease",
            1,
            3
        );

        Assert.IsType<Success>((await collector.CollectAsync(this.Details, job, TestContext.Current.CancellationToken)).Value);
    }

    public Task<InvestigationContext> ContextAsync(int budget = int.MaxValue) =>
        new InvestigationContextBuilder(this, this._redactor, this.Options)
            .BuildAsync(this.Details, budget, TestContext.Current.CancellationToken);

    public static LogEntry Log(string message, params (string Name, string Value)[] labels) =>
        new(Now.AddMinutes(-5), message, labels.ToDictionary(x => x.Name, x => x.Value));

    public static MetricSeries Metric(string service, params double[] values) =>
        new(
            "http_requests_total",
            new Dictionary<string, string> { ["service"] = service },
            [.. values.Select((x, i) => new MetricSample(Now.AddMinutes(i - values.Length), x))]
        );

    public Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result<MetricSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        CancellationToken cancellationToken
    )
    {
        lock (this.Queries)
        {
            this.Queries.Add(query);
        }

        return Task.FromResult<Result<MetricSignalResult>>(
            new MetricSignalResult("promql", "requests/second", TimeSpan.FromSeconds(30), this.Series(query), false)
        );
    }

    public Task<Result<LogSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        int limit,
        CancellationToken cancellationToken
    )
    {
        lock (this.Queries)
        {
            this.Queries.Add(query);
        }

        IReadOnlyList<LogEntry> entries = this.Entries(limit);

        return Task.FromResult<Result<LogSignalResult>>(
            new LogSignalResult("logql", [.. entries.Take(limit)], entries.Count > limit)
        );
    }

    public Task<IReadOnlyList<EvidenceCollection>> ListCollectionsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyList<EvidenceCollection>>([.. this.Collections]);

    public Task<IReadOnlyList<EvidenceItem>> ListItemsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyList<EvidenceItem>>([.. this.Items]);

    public Task<IReadOnlyList<EvidenceRequest>> ListRequestsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyList<EvidenceRequest>>([]);

    public void Add(EvidenceRequest request, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    public Task<IReadOnlyList<EvidenceSummary>> ListSummariesAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<EvidenceItem?> GetItemAsync(Guid workspaceId, Guid investigationId, Guid evidenceId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<bool> HasItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult(this.Items.Count > 0);

    public void Add(EvidenceCollection collection, IEnumerable<EvidenceItem> items)
    {
        this.Collections.Add(collection);
        this.Items.AddRange(items);
    }

    public void Replace(EvidenceCollection collection, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    public Task<int> RemoveOfFinishedInvestigationsAsync(
        DateTimeOffset cutoff,
        IReadOnlyCollection<Guid> except,
        CancellationToken cancellationToken
    ) =>
        throw new NotSupportedException();

    public Task<JobWriteResult> WriteAsync(
        ClaimedJob job,
        Func<JobSubject, JobDisposition> decide,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        Assert.Equal(JobDispositionKind.Keep, decide(new JobSubject(this._investigation)).Kind);

        return Task.FromResult(JobWriteResult.LeaseLost);
    }

    public Task<ClaimedJob?> ClaimAsync(
        string workerName,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => throw new NotSupportedException();

    public Task<HeartbeatResult> HeartbeatAsync(
        ClaimedJob job,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => throw new NotSupportedException();

    public Task<bool> ReleaseAsync(ClaimedJob job, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<int> SweepExhaustedAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<int> RemoveFinishedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Result<ProtectedCredentials> Protect(CredentialOwner owner, IntegrationCredentials credentials) =>
        throw new NotSupportedException();

    public Result<IntegrationCredentials> Unprotect(CredentialOwner owner, ProtectedCredentials credentials) =>
        throw new NotSupportedException();
}
