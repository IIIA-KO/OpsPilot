using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Integrations.Loki;
using OpsPilot.Integrations.Prometheus;

namespace OpsPilot.Integrations.Tests;

public sealed class SignalQueryTests
{
    private const string NoSeries = """{"status":"success","data":{"resultType":"matrix","result":[]}}""";
    private const string NoStreams = """{"status":"success","data":{"resultType":"streams","result":[]}}""";

    private static readonly DateTimeOffset End = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);

    private readonly FakeClient _client = new();

    [Theory]
    [InlineData(5, "15")]
    [InlineData(60, "30")]
    [InlineData(360, "60")]
    [InlineData(1440, "300")]
    public async Task Metrics_ShouldUseStepOfTheTimeRange(int minutes, string step)
    {
        await this.MetricsAsync(EvidenceSignal.RequestRate, "api", new IntegrationLimits(), minutes);

        Assert.Equal(step, this._client.Query["step"]);
    }

    [Fact]
    public async Task Metrics_ShouldUseLongerStep_WhenSampleLimitIsLow()
    {
        await this.MetricsAsync(EvidenceSignal.RequestRate, "api", new IntegrationLimits { MaximumSamplesPerSeries = 11 }, 1440);

        Assert.Equal("8640", this._client.Query["step"]);
        Assert.Contains("[8640s]", this._client.Query["query"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(EvidenceSignal.RequestRate)]
    [InlineData(EvidenceSignal.ErrorRate)]
    [InlineData(EvidenceSignal.Latency)]
    public async Task Metrics_ShouldEscapeServiceName(EvidenceSignal signal)
    {
        await this.MetricsAsync(signal, """a"} or up{b="\""", new IntegrationLimits(), 5);

        string query = this._client.Query["query"];
        Assert.Contains(@"service=""a\""} or up{b=\""\\""", query, StringComparison.Ordinal);
        Assert.DoesNotContain("""service="a"}""", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logs_ShouldEscapeServiceName()
    {
        await this.LogsAsync("""a"} |= `x` {b="\""");

        Assert.StartsWith(
            @"{service=""a\""} |= `x` {b=\""\\""}",
            this._client.Query["query"],
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Logs_ShouldSelectAllServices_WhenNoServiceIsGiven()
    {
        await this.LogsAsync(null);

        Assert.StartsWith("{service=~\".+\"}", this._client.Query["query"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Providers_ShouldRejectSignalsTheyDoNotHave()
    {
        Assert.Equal(
            ProviderErrors.UnsupportedCapability,
            (await this.MetricsAsync(EvidenceSignal.ErrorLogs, null, new IntegrationLimits(), 5)).Value
        );
        Assert.Equal(ProviderErrors.UnsupportedCapability, (await this.LogsAsync(null, EvidenceSignal.Latency)).Value);
        Assert.Null(this._client.Path);
    }

    private Task<Result<MetricSignalResult>> MetricsAsync(
        EvidenceSignal signal,
        string? service,
        IntegrationLimits limits,
        int minutes
    )
    {
        this._client.Json = NoSeries;

        return new PrometheusProvider(this._client, limits, TimeProvider.System).CollectAsync(
            TestTransport.Connection(new Uri("https://provider.test")),
            new SignalQuery(signal, "service", service, new QueryTimeRange(End.AddMinutes(-minutes), End)),
            TestContext.Current.CancellationToken
        );
    }

    private Task<Result<LogSignalResult>> LogsAsync(string? service, EvidenceSignal signal = EvidenceSignal.ErrorLogs)
    {
        this._client.Json = NoStreams;

        return new LokiProvider(this._client, new IntegrationLimits(), TimeProvider.System).CollectAsync(
            TestTransport.Connection(new Uri("https://provider.test"), provider: IntegrationProviderType.Loki),
            new SignalQuery(signal, "service", service, new QueryTimeRange(End.AddMinutes(-5), End)),
            10,
            TestContext.Current.CancellationToken
        );
    }
}
