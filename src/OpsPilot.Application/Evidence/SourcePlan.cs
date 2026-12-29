using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Evidence;

internal sealed record PlannedSource(Integration Integration, IReadOnlyList<EvidenceSignal> Signals);

// Every query gets a fixed share of the limits, so the result does not depend on which query finishes first
// and a repeated attempt cannot go over the limits.
internal sealed class SourcePlan
{
    public const int MetricSignalCount = 3;

    private static readonly EvidenceSignal[] MetricSignals =
        [EvidenceSignal.RequestRate, EvidenceSignal.ErrorRate, EvidenceSignal.Latency];

    private static readonly EvidenceSignal[] LogSignals = [EvidenceSignal.ErrorLogs];

    private SourcePlan(IReadOnlyList<PlannedSource> sources, int logEntries, int metricSeries, int bytes)
    {
        this.Sources = sources;
        this.LogEntriesPerQuery = logEntries;
        this.MetricSeriesPerQuery = metricSeries;
        this.BytesPerQuery = bytes;
    }

    public IReadOnlyList<PlannedSource> Sources { get; }

    public int LogEntriesPerQuery { get; }

    public int MetricSeriesPerQuery { get; }

    public int BytesPerQuery { get; }

    public static SourcePlan Create(
        IEnumerable<Integration> integrations,
        IntegrationProviderRegistry providers,
        EvidenceOptions options,
        IntegrationLimits limits
    )
    {
        PlannedSource[] sources =
        [
            .. integrations.OrderBy(x => x.Id).Select(x => new PlannedSource(x, SignalsOf(x, providers))),
        ];
        int logQueries = sources.Sum(x => x.Signals.Count(signal => LogSignals.Contains(signal)));
        int metricQueries = sources.Sum(x => x.Signals.Count) - logQueries;
        int logEntries = Math.Min(options.MaximumLogEntries / Math.Max(1, logQueries), limits.MaximumLogEntries);

        return new SourcePlan(
            sources,
            logEntries,
            (options.MaximumEvidenceItems - (logEntries * logQueries)) / Math.Max(1, metricQueries),
            options.MaximumEvidencePayloadBytes / Math.Max(1, logQueries + metricQueries)
        );
    }

    public static bool Supports(Integration integration, EvidenceSignal signal, IntegrationProviderRegistry providers) =>
        providers.Get<IIntegrationProvider>(integration.ProviderType).Value is IIntegrationProvider provider
        && provider.Capabilities.HasFlag(
            MetricSignals.Contains(signal) ? IntegrationCapabilities.Metrics : IntegrationCapabilities.Logs
        );

    private static EvidenceSignal[] SignalsOf(Integration integration, IntegrationProviderRegistry providers)
    {
        if (providers.Get<IIntegrationProvider>(integration.ProviderType).Value is not IIntegrationProvider provider)
        {
            throw new InvalidOperationException($"No provider is registered for {integration.ProviderType}.");
        }

        return
        [
            .. provider.Capabilities.HasFlag(IntegrationCapabilities.Metrics) ? MetricSignals : [],
            .. provider.Capabilities.HasFlag(IntegrationCapabilities.Logs) ? LogSignals : [],
        ];
    }
}
