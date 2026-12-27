using System.Globalization;
using System.Text.Json;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Prometheus;

public sealed class PrometheusProvider : IMetricsProvider
{
    private const string InstantQueryPath = "api/v1/query";
    private const string RangeQueryPath = "api/v1/query_range";

    private readonly IIntegrationHttpClient _client;
    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;

    public PrometheusProvider(IIntegrationHttpClient client, IntegrationLimits limits, TimeProvider timeProvider)
    {
        this._client = client;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public IntegrationProviderType ProviderType => IntegrationProviderType.Prometheus;

    public IntegrationCapabilities Capabilities => IntegrationCapabilities.Metrics;

    public async Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        // A real query, because the health pages of Prometheus often skip the authentication in front of it.
        Result<MetricQueryResult> result = await this.QueryAsync(
            connection,
            new InstantMetricQuery("vector(1)", this._timeProvider.GetUtcNow()),
            cancellationToken
        );

        return result switch
        {
            MetricQueryResult { Series.Count: 1 } => new Success(),
            MetricQueryResult => ProviderErrors.InvalidResponse,
            Error error => error,
        };
    }

    public async Task<Result<MetricSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        TimeSpan step = this.StepFor(query.TimeRange.Duration);
        if (SignalTemplates.For(query, step) is not { } template)
        {
            return ProviderErrors.UnsupportedCapability;
        }

        Result<MetricQueryResult> result = await this.QueryRangeAsync(
            connection,
            new RangeMetricQuery(template.Query, query.TimeRange, step),
            cancellationToken
        );

        return result switch
        {
            MetricQueryResult metrics => new MetricSignalResult(
                template.Query,
                template.Unit,
                step,
                metrics.Series,
                metrics.IsTruncated
            ),
            Error error => error,
        };
    }

    internal Task<Result<MetricQueryResult>> QueryAsync(
        IntegrationConnection connection,
        InstantMetricQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        return this.SendAsync(
            connection,
            InstantQueryPath,
            query.Query,
            new Dictionary<string, string> { ["time"] = ToUnixTime(query.Time) },
            cancellationToken
        );
    }

    internal async Task<Result<MetricQueryResult>> QueryRangeAsync(
        IntegrationConnection connection,
        RangeMetricQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.TimeRange.Duration <= TimeSpan.Zero
            || query.TimeRange.Start > this._timeProvider.GetUtcNow()
            || query.Step < TimeSpan.FromSeconds(1))
        {
            return ProviderErrors.InvalidQuery;
        }

        if (query.TimeRange.Duration > TimeSpan.FromHours(this._limits.MaximumQueryRangeHours)
            || (query.TimeRange.Duration.Ticks / query.Step.Ticks) + 1 > this._limits.MaximumSamplesPerSeries)
        {
            return ProviderErrors.QueryLimitExceeded;
        }

        return await this.SendAsync(
            connection,
            RangeQueryPath,
            query.Query,
            new Dictionary<string, string>
            {
                ["start"] = ToUnixTime(query.TimeRange.Start),
                ["end"] = ToUnixTime(query.TimeRange.End),
                ["step"] = query.Step.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture),
            },
            cancellationToken
        );
    }

    private async Task<Result<MetricQueryResult>> SendAsync(
        IntegrationConnection connection,
        string path,
        string query,
        Dictionary<string, string> parameters,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return ProviderErrors.InvalidQuery;
        }

        parameters["query"] = query;
        // One more than allowed, so that a full answer can be told from a cut one.
        parameters["limit"] = (this._limits.MaximumSeries + 1).ToString(CultureInfo.InvariantCulture);

        Result<JsonDocument> response = await this._client.GetJsonAsync(connection, path, parameters, cancellationToken);
        if (response is Error error)
        {
            return error;
        }

        using var document = (JsonDocument)response.Value!;

        return PrometheusResponse.Parse(document.RootElement, this._limits);
    }

    private TimeSpan StepFor(TimeSpan duration)
    {
        double suggested = duration.TotalMinutes switch
        {
            <= 15 => 15,
            <= 60 => 30,
            <= 360 => 60,
            _ => 300,
        };
        double smallest = Math.Ceiling(duration.TotalSeconds / Math.Max(1, this._limits.MaximumSamplesPerSeries - 1));

        return TimeSpan.FromSeconds(Math.Max(suggested, smallest));
    }

    private static string ToUnixTime(DateTimeOffset time) =>
        (time.ToUnixTimeMilliseconds() / 1000m).ToString("0.###", CultureInfo.InvariantCulture);
}
