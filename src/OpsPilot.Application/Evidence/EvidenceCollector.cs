using Microsoft.Extensions.Logging;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Evidence;

public sealed partial class EvidenceCollector
{
    // The rest of the job's time is for saving. A job that runs out of time fails the whole investigation.
    private const double ShareOfExecutionTime = 0.8;

    private readonly IIntegrationRepository _integrations;
    private readonly IEvidenceRepository _evidence;
    private readonly IJobQueue _jobQueue;
    private readonly IntegrationConnector _connector;
    private readonly IntegrationProviderRegistry _providers;
    private readonly EvidenceNormalizer _normalizer;
    private readonly EvidenceOptions _options;
    private readonly IntegrationLimits _limits;
    private readonly JobOptions _jobOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EvidenceCollector> _logger;

    public EvidenceCollector(
        IIntegrationRepository integrations,
        IEvidenceRepository evidence,
        IJobQueue jobQueue,
        IntegrationConnector connector,
        IntegrationProviderRegistry providers,
        SensitiveDataRedactor redactor,
        EvidenceOptions options,
        IntegrationLimits limits,
        JobOptions jobOptions,
        TimeProvider timeProvider,
        ILogger<EvidenceCollector> logger
    )
    {
        this._integrations = integrations;
        this._evidence = evidence;
        this._jobQueue = jobQueue;
        this._connector = connector;
        this._providers = providers;
        this._normalizer = new EvidenceNormalizer(redactor, options, timeProvider);
        this._options = options;
        this._limits = limits;
        this._jobOptions = jobOptions;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    public async Task<Result> CollectAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(job);

        var plan = SourcePlan.Create(
            await this._integrations.ListSelectedAsync(
                investigation.WorkspaceId,
                investigation.IntegrationIds,
                cancellationToken
            ),
            this._providers,
            this._options,
            this._limits
        );
        IReadOnlyList<EvidenceCollection> earlier = await this._evidence.ListCollectionsAsync(
            investigation.WorkspaceId,
            investigation.Id,
            cancellationToken
        );
        HashSet<(Guid, EvidenceSignal)> known = [.. earlier.Select(Key)];
        HashSet<(Guid, EvidenceSignal)> settled = [.. earlier.Where(x => IsSettled(x, job)).Select(Key)];

        CollectedSignal[] collected = await this.QueryAsync(investigation, job, plan, settled, cancellationToken);
        await this.SaveAsync(job, collected, known, cancellationToken);

        CollectedSignal[] retryable = [.. collected.Where(x => ProviderErrors.IsTransient(x.Collection.ErrorCode))];
        if (retryable.Length > 0 && job.Attempts < job.MaxAttempts)
        {
            throw new TransientJobException($"{retryable.Length} evidence queries failed for now.")
            {
                RetryAfter = retryable.Max(x => x.RetryAfter),
            };
        }

        IEnumerable<EvidenceCollection> all = earlier.Where(x => settled.Contains(Key(x))).Concat(collected.Select(x => x.Collection));

        return all.All(x => x.Outcome == CollectionOutcome.Failed) ? EvidenceErrors.NoSourceAvailable : new Success();
    }

    private async Task<CollectedSignal[]> QueryAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        SourcePlan plan,
        HashSet<(Guid, EvidenceSignal)> settled,
        CancellationToken cancellationToken
    )
    {
        using var timeLimit = new CancellationTokenSource(
            TimeSpan.FromSeconds(this._jobOptions.ExecutionTimeLimitSeconds * ShareOfExecutionTime),
            this._timeProvider
        );
        using var queries = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var range = new QueryTimeRange(investigation.From, investigation.To < now ? investigation.To : now);
        var results = new List<CollectedSignal>[plan.Sources.Count];
        // The sources run in parallel, but the repository can do one thing at a time.
        using var repository = new SemaphoreSlim(1);

        await Parallel.ForAsync(
            0,
            plan.Sources.Count,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = this._options.MaximumConcurrentSources,
                CancellationToken = cancellationToken,
            },
            async (index, _) =>
            {
                PlannedSource source = plan.Sources[index];
                results[index] = await this.QuerySourceAsync(
                    source with { Signals = [.. source.Signals.Where(x => !settled.Contains((source.Integration.Id, x)))] },
                    signal => new EvidenceCollectionKey(
                        investigation.WorkspaceId,
                        investigation.Id,
                        source.Integration.Id,
                        signal,
                        source.Integration.ProviderType.ToString(),
                        job.Id
                    ),
                    signal => new SignalQuery(
                        signal,
                        source.Integration.Settings.ServiceLabel,
                        investigation.ServiceName,
                        range
                    ),
                    plan,
                    repository,
                    queries.Token,
                    cancellationToken
                );
            }
        );

        return [.. results.SelectMany(x => x)];
    }

    // One query at a time per source, so that a source that is down or refuses us is not asked again and again.
    private async Task<List<CollectedSignal>> QuerySourceAsync(
        PlannedSource source,
        Func<EvidenceSignal, EvidenceCollectionKey> keyFor,
        Func<EvidenceSignal, SignalQuery> queryFor,
        SourcePlan plan,
        SemaphoreSlim repository,
        CancellationToken queries,
        CancellationToken cancellationToken
    )
    {
        List<CollectedSignal> results = [];
        Error? stopped = null;

        foreach (EvidenceSignal signal in source.Signals)
        {
            EvidenceCollectionKey key = keyFor(signal);
            CollectedSignal result;
            if (stopped is not null)
            {
                result = this.Failed(key, stopped);
            }
            else
            {
                try
                {
                    result = await this.OpenAsync(key, repository, queries) switch
                    {
                        IntegrationConnection connection =>
                            await this.QuerySignalAsync(key, queryFor(signal), connection, plan, queries),
                        Error error => this.Failed(key, error),
                    };
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    stopped = ProviderErrors.Timeout;
                    result = this.Failed(key, stopped);
                }
            }

            if (result.Error is { } failure && StopsSource(failure))
            {
                stopped = failure;
            }

            this.LogCollected(
                key.InvestigationId,
                key.IntegrationId,
                key.Signal,
                result.Collection.Outcome,
                result.Collection.ItemCount,
                result.Collection.ErrorCode
            );
            results.Add(result);
        }

        return results;
    }

    // Read again before every query, so that disabling or deleting an integration works at once.
    private async Task<Result<IntegrationConnection>> OpenAsync(
        EvidenceCollectionKey key,
        SemaphoreSlim repository,
        CancellationToken cancellationToken
    )
    {
        await repository.WaitAsync(cancellationToken);
        IReadOnlyList<Integration> found;
        try
        {
            found = await this._integrations.ListSelectedAsync(key.WorkspaceId, [key.IntegrationId], cancellationToken);
        }
        finally
        {
            repository.Release();
        }

        if (found is not [{ DeletedAt: null } integration])
        {
            return IntegrationErrors.NotFound;
        }

        return integration.Status == IntegrationStatus.Disabled
            ? IntegrationErrors.Disabled
            : this._connector.Connect(integration, this._limits.MaximumTimeoutSeconds);
    }

    private async Task<CollectedSignal> QuerySignalAsync(
        EvidenceCollectionKey key,
        SignalQuery query,
        IntegrationConnection connection,
        SourcePlan plan,
        CancellationToken cancellationToken
    )
    {
        if (this._providers.Get<IMetricsProvider>(connection.ProviderType).Value is IMetricsProvider metrics
            && query.Signal != EvidenceSignal.ErrorLogs)
        {
            return await metrics.CollectAsync(connection, query, cancellationToken) switch
            {
                MetricSignalResult result => this.Collected(
                    key,
                    result.Query,
                    now => this._normalizer.Metrics(
                        key,
                        query,
                        result,
                        new EvidenceShare(plan.MetricSeriesPerQuery, plan.BytesPerQuery),
                        now,
                        cancellationToken
                    )
                ),
                Error error => this.Failed(key, error),
            };
        }

        if (this._providers.Get<ILogsProvider>(connection.ProviderType).Value is ILogsProvider logs)
        {
            return await logs.CollectAsync(connection, query, plan.LogEntriesPerQuery, cancellationToken) switch
            {
                LogSignalResult result => this.Collected(
                    key,
                    result.Query,
                    now => this._normalizer.Logs(
                        key,
                        query,
                        result,
                        new EvidenceShare(plan.LogEntriesPerQuery, plan.BytesPerQuery),
                        now,
                        cancellationToken
                    )
                ),
                Error error => this.Failed(key, error),
            };
        }

        return this.Failed(key, ProviderErrors.UnsupportedCapability);
    }

    private CollectedSignal Collected(
        EvidenceCollectionKey key,
        string query,
        Func<DateTimeOffset, NormalizedEvidence> normalize
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        NormalizedEvidence evidence = normalize(now);

        return new CollectedSignal(
            EvidenceCollection.Finished(
                key,
                query,
                evidence.Items.Count,
                evidence.WithheldCount,
                evidence.IsTruncated,
                now
            ),
            evidence.Items,
            null
        );
    }

    private CollectedSignal Failed(EvidenceCollectionKey key, Error error) =>
        new(EvidenceCollection.Failed(key, error, this._timeProvider.GetUtcNow()), [], error);

    // The job queue saves these rows together with its check that this job still holds its lease.
    private Task SaveAsync(
        ClaimedJob job,
        CollectedSignal[] collected,
        HashSet<(Guid, EvidenceSignal)> known,
        CancellationToken cancellationToken
    )
    {
        if (collected.Length == 0)
        {
            return Task.CompletedTask;
        }

        return this._jobQueue.WriteAsync(
            job,
            investigation =>
            {
                if (investigation.Status == InvestigationStatus.CollectingEvidence
                    && investigation.CancellationRequestedAt is null)
                {
                    foreach (CollectedSignal signal in collected)
                    {
                        if (known.Contains(Key(signal.Collection)))
                        {
                            this._evidence.Replace(signal.Collection, signal.Items);
                        }
                        else
                        {
                            this._evidence.Add(signal.Collection, signal.Items);
                        }
                    }
                }

                return JobDisposition.Keep;
            },
            this._timeProvider.GetUtcNow(),
            cancellationToken
        );
    }

    // A failure that will not go away stays settled for this job. A retry by the user starts a new job and asks again.
    private static bool IsSettled(EvidenceCollection collection, ClaimedJob job) =>
        collection.Outcome != CollectionOutcome.Failed
        || collection.JobId == job.Id && !ProviderErrors.IsTransient(collection.ErrorCode);

    private static bool StopsSource(Error error) =>
        error.Code == ProviderErrors.Unauthorized.Code
        || error.Code == ProviderErrors.RateLimited.Code
        || error.Code == ProviderErrors.Unavailable.Code
        || error.Code == ProviderErrors.Timeout.Code
        || error.Code == ProviderErrors.Busy.Code;

    private static (Guid IntegrationId, EvidenceSignal Signal) Key(EvidenceCollection collection) =>
        (collection.IntegrationId, collection.Signal);

    [LoggerMessage(
        LogLevel.Information,
        "Evidence query of investigation {InvestigationId}: integration {IntegrationId}, signal {Signal}, outcome {Outcome}, {ItemCount} item(s), error {ErrorCode}."
    )]
    private partial void LogCollected(
        Guid investigationId,
        Guid integrationId,
        EvidenceSignal signal,
        CollectionOutcome outcome,
        int itemCount,
        string? errorCode
    );

    private sealed record CollectedSignal(EvidenceCollection Collection, IReadOnlyList<EvidenceItem> Items, Error? Error)
    {
        public TimeSpan? RetryAfter => (this.Error as ThrottledError)?.RetryAfter;
    }
}
