using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Integrations.Abstractions;

[Flags]
public enum IntegrationCapabilities
{
    None = 0,
    Metrics = 1,
    Logs = 2,
}

public interface IIntegrationProvider
{
    IntegrationProviderType ProviderType { get; }

    IntegrationCapabilities Capabilities { get; }

    Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken);
}

public interface IMetricsProvider : IIntegrationProvider
{
    Task<Result<MetricQueryResult>> QueryAsync(
        IntegrationConnection connection,
        InstantMetricQuery query,
        CancellationToken cancellationToken
    );

    Task<Result<MetricQueryResult>> QueryRangeAsync(
        IntegrationConnection connection,
        RangeMetricQuery query,
        CancellationToken cancellationToken
    );
}

public interface ILogsProvider : IIntegrationProvider
{
    Task<Result<LogQueryResult>> QueryRangeAsync(
        IntegrationConnection connection,
        LogQuery query,
        CancellationToken cancellationToken
    );
}
