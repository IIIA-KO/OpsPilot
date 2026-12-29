using System.Globalization;
using System.Text.Json;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Loki;

public sealed class LokiProvider : ILogsProvider
{
    private const string RangeQueryPath = "loki/api/v1/query_range";
    private const string LabelsPath = "loki/api/v1/labels";

    private static readonly TimeSpan HealthCheckRange = TimeSpan.FromMinutes(5);

    private readonly IIntegrationHttpClient _client;
    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;

    public LokiProvider(IIntegrationHttpClient client, IntegrationLimits limits, TimeProvider timeProvider)
    {
        this._client = client;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public IntegrationProviderType ProviderType => IntegrationProviderType.Loki;

    public IntegrationCapabilities Capabilities => IntegrationCapabilities.Logs;

    public async Task<Result> CheckHealthAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        // Not /ready, which often skips the authentication in front of Loki.
        Result<JsonDocument> response = await this._client.GetJsonAsync(
            connection,
            LabelsPath,
            new Dictionary<string, string>
            {
                ["start"] = ToUnixNanoseconds(now - HealthCheckRange),
                ["end"] = ToUnixNanoseconds(now),
            },
            cancellationToken
        );
        if (response is Error error)
        {
            return error;
        }

        using var document = (JsonDocument)response.Value!;

        return LokiResponse.IsSuccess(document.RootElement) ? new Success() : ProviderErrors.InvalidResponse;
    }

    public async Task<Result<LogSignalResult>> CollectAsync(
        IntegrationConnection connection,
        SignalQuery query,
        int limit,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        string? template = query.Signal switch
        {
            EvidenceSignal.ErrorLogs => SignalTemplates.ErrorLogs(query),
            EvidenceSignal.Logs => SignalTemplates.Logs(query),
            _ => null,
        };
        if (template is null)
        {
            return ProviderErrors.UnsupportedCapability;
        }

        Result<LogQueryResult> result = await this.QueryRangeAsync(
            connection,
            new LogQuery(template, query.TimeRange, limit),
            cancellationToken
        );

        return result switch
        {
            LogQueryResult logs => new LogSignalResult(template, logs.Entries, logs.IsTruncated),
            Error error => error,
        };
    }

    internal async Task<Result<LogQueryResult>> QueryRangeAsync(
        IntegrationConnection connection,
        LogQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query.Query)
            || query.TimeRange.Duration <= TimeSpan.Zero
            || query.TimeRange.Start > this._timeProvider.GetUtcNow()
            || query.Limit < 1)
        {
            return ProviderErrors.InvalidQuery;
        }

        if (query.TimeRange.Duration > TimeSpan.FromHours(this._limits.MaximumQueryRangeHours)
            || query.Limit > this._limits.MaximumLogEntries)
        {
            return ProviderErrors.QueryLimitExceeded;
        }

        Result<JsonDocument> response = await this._client.GetJsonAsync(
            connection,
            RangeQueryPath,
            new Dictionary<string, string>
            {
                ["query"] = query.Query,
                ["start"] = ToUnixNanoseconds(query.TimeRange.Start),
                ["end"] = ToUnixNanoseconds(query.TimeRange.End),
                // One more than asked for, so that a full answer can be told from a cut one.
                ["limit"] = (query.Limit + 1).ToString(CultureInfo.InvariantCulture),
                ["direction"] = "forward",
            },
            cancellationToken
        );
        if (response is Error error)
        {
            return error;
        }

        using var document = (JsonDocument)response.Value!;

        return LokiResponse.Parse(document.RootElement, query.Limit);
    }

    private static string ToUnixNanoseconds(DateTimeOffset time) =>
        ((time - DateTimeOffset.UnixEpoch).Ticks * TimeSpan.NanosecondsPerTick).ToString(CultureInfo.InvariantCulture);
}
