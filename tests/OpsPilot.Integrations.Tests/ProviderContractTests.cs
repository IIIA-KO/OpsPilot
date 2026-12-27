using System.Text.Json;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Integrations.Loki;
using OpsPilot.Integrations.Prometheus;

namespace OpsPilot.Integrations.Tests;

internal sealed class FakeClient : IIntegrationHttpClient
{
    public string Json { get; set; } = "{}";

    public Error? Failure { get; set; }

    public string? Path { get; private set; }

    public IReadOnlyDictionary<string, string> Query { get; private set; } = new Dictionary<string, string>();

    public Task<Result<JsonDocument>> GetJsonAsync(
        IntegrationConnection connection,
        string path,
        IReadOnlyDictionary<string, string> query,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        this.Path = path;
        this.Query = query;

        return Task.FromResult<Result<JsonDocument>>(this.Failure is { } error ? error : JsonDocument.Parse(this.Json));
    }
}

public abstract class ProviderContractTests
{
    internal FakeClient Client { get; } = new();

    protected static IntegrationLimits Limits { get; } =
        new() { MaximumSeries = 2, MaximumSamplesPerSeries = 3, MaximumLogEntries = 5 };

    protected static DateTimeOffset End { get; } = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);

    protected abstract IIntegrationProvider Provider { get; }

    protected abstract string HealthyAnswer { get; }

    protected abstract Task<Error?> QueryAsync(QueryTimeRange range, CancellationToken cancellationToken);

    protected IntegrationConnection Connection =>
        TestTransport.Connection(new Uri("https://provider.test"), provider: this.Provider.ProviderType);

    [Fact]
    public async Task HealthCheck_ShouldSucceed_WhenProviderAnswers()
    {
        this.Client.Json = this.HealthyAnswer;

        Result result = await this.Provider.CheckHealthAsync(this.Connection, TestContext.Current.CancellationToken);

        Assert.IsType<Success>(result.Value);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"status":"error"}""")]
    [InlineData("""{"status":1}""")]
    [InlineData("""{"status":"\ud800"}""")]
    public async Task HealthCheckAndQuery_ShouldReturnInvalidResponse_WhenAnswerIsFromAnotherService(string json)
    {
        this.Client.Json = json;

        Result health = await this.Provider.CheckHealthAsync(this.Connection, TestContext.Current.CancellationToken);
        Error? query = await this.QueryAsync(new QueryTimeRange(End.AddSeconds(-2), End), TestContext.Current.CancellationToken);

        Assert.Equal(ProviderErrors.InvalidResponse, Assert.IsType<Error>(health.Value));
        Assert.Equal(ProviderErrors.InvalidResponse, query);
    }

    [Fact]
    public async Task HealthCheckAndQuery_ShouldPassTransportErrorOn()
    {
        this.Client.Failure = ProviderErrors.Unauthorized;

        Result health = await this.Provider.CheckHealthAsync(this.Connection, TestContext.Current.CancellationToken);
        Error? query = await this.QueryAsync(new QueryTimeRange(End.AddSeconds(-2), End), TestContext.Current.CancellationToken);

        Assert.Equal(ProviderErrors.Unauthorized, Assert.IsType<Error>(health.Value));
        Assert.Equal(ProviderErrors.Unauthorized, query);
    }

    [Fact]
    public async Task Query_ShouldNotBeSent_WhenTimeRangeIsNotAllowed()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(ProviderErrors.InvalidQuery, await this.QueryAsync(new QueryTimeRange(End, End), cancellationToken));
        Assert.Equal(ProviderErrors.InvalidQuery, await this.QueryAsync(new QueryTimeRange(End, End.AddHours(-1)), cancellationToken));
        Assert.Equal(
            ProviderErrors.QueryLimitExceeded,
            await this.QueryAsync(new QueryTimeRange(End.AddHours(-25), End), cancellationToken)
        );
        Assert.Null(this.Client.Path);
    }

    [Fact]
    public async Task Query_ShouldThrowCancellation_WhenCallerCancels()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            this.QueryAsync(new QueryTimeRange(End.AddSeconds(-2), End), new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Registry_ShouldReturnClearError_WhenCapabilityIsMissing()
    {
        var registry = new IntegrationProviderRegistry([this.Provider]);
        IntegrationProviderType other = this.Provider.ProviderType == IntegrationProviderType.Loki
            ? IntegrationProviderType.Prometheus
            : IntegrationProviderType.Loki;

        object? metrics = registry.Get<IMetricsProvider>(this.Provider.ProviderType).Value;
        object? logs = registry.Get<ILogsProvider>(this.Provider.ProviderType).Value;

        Assert.Equal(this.Provider.Capabilities.HasFlag(IntegrationCapabilities.Metrics), metrics is IMetricsProvider);
        Assert.Equal(this.Provider.Capabilities.HasFlag(IntegrationCapabilities.Logs), logs is ILogsProvider);
        Assert.Contains(ProviderErrors.UnsupportedCapability, new[] { metrics, logs });
        Assert.Equal(ProviderErrors.UnsupportedCapability, registry.Get<IIntegrationProvider>(other).Value);
    }
}

public sealed class PrometheusProviderTests : ProviderContractTests
{
    private readonly PrometheusProvider _provider;

    public PrometheusProviderTests()
    {
        this._provider = new PrometheusProvider(this.Client, Limits, TimeProvider.System);
    }

    protected override IIntegrationProvider Provider => this._provider;

    protected override string HealthyAnswer =>
        """{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1766239200,"1"]}]}}""";

    [Fact]
    public async Task Query_ShouldMapVectorAndSpecialValues()
    {
        this.Client.Json = """
            {"status":"success","data":{"resultType":"vector","result":[
              {"metric":{"__name__":"up","job":"api"},"value":[1766239200.123,"NaN"]},
              {"metric":{"job":"db"},"value":[1766239200,"+Inf"]}]}}
            """;

        MetricQueryResult result = Assert.IsType<MetricQueryResult>((await this._provider.QueryAsync(
            this.Connection,
            new InstantMetricQuery("up", End),
            TestContext.Current.CancellationToken
        )).Value);

        Assert.Equal("api/v1/query", this.Client.Path);
        Assert.Equal("up", this.Client.Query["query"]);
        Assert.Equal("3", this.Client.Query["limit"]);
        Assert.False(result.IsTruncated);
        Assert.Equal("up", result.Series[0].MetricName);
        Assert.Equal(new Dictionary<string, string> { ["job"] = "api" }, result.Series[0].Labels);
        MetricSample sample = Assert.Single(result.Series[0].Samples);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1766239200123), sample.Timestamp);
        Assert.True(double.IsNaN(sample.Value));
        Assert.Null(result.Series[1].MetricName);
        Assert.Equal(double.PositiveInfinity, Assert.Single(result.Series[1].Samples).Value);
    }

    [Fact]
    public async Task QueryRange_ShouldSendRangeAndMarkCutResult()
    {
        const string Series = """{"metric":{},"values":[[1,"1.5"],[2,"-2e3"]]}""";
        this.Client.Json =
            $$$"""{"status":"success","data":{"resultType":"matrix","result":[{{{Series}}},{{{Series}}},{{{Series}}}]}}""";

        MetricQueryResult result = Assert.IsType<MetricQueryResult>((await this._provider.QueryRangeAsync(
            this.Connection,
            new RangeMetricQuery("up", new QueryTimeRange(End.AddSeconds(-30), End), TimeSpan.FromSeconds(15)),
            TestContext.Current.CancellationToken
        )).Value);

        Assert.Equal("api/v1/query_range", this.Client.Path);
        Assert.Equal("15", this.Client.Query["step"]);
        Assert.Equal(End.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture), this.Client.Query["end"]);
        Assert.True(result.IsTruncated);
        Assert.Equal(2, result.Series.Count);
        Assert.Equal([1.5, -2000], result.Series[0].Samples.Select(x => x.Value));
    }

    [Fact]
    public async Task QueryRange_ShouldNotBeSent_WhenStepGivesTooManySamples()
    {
        Result<MetricQueryResult> result = await this._provider.QueryRangeAsync(
            this.Connection,
            new RangeMetricQuery("up", new QueryTimeRange(End.AddMinutes(-1), End), TimeSpan.FromSeconds(1)),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ProviderErrors.QueryLimitExceeded, Assert.IsType<Error>(result.Value));
        Assert.Null(this.Client.Path);
    }

    [Theory]
    [InlineData("""{"resultType":"scalar","result":[1,"1"]}""", "Integrations.UnsupportedResult")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{},"histogram":[1,{}]}]}""", "Integrations.UnsupportedResult")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{},"value":[1]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{},"value":[1,"abc"]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"vector","result":[{"metric":{},"value":[1e300,"1"]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"matrix","result":{}}""", "Integrations.InvalidResponse")]
    [InlineData(
        """{"resultType":"matrix","result":[{"metric":{},"values":[[1,"1"],[2,"1"],[3,"1"],[4,"1"]]}]}""",
        "Integrations.QueryLimitExceeded"
    )]
    public async Task Query_ShouldReturnError_WhenResultCannotBeUsed(string data, string code)
    {
        this.Client.Json = $$"""{"status":"success","data":{{data}}}""";

        Result<MetricQueryResult> result = await this._provider.QueryAsync(
            this.Connection,
            new InstantMetricQuery("up", End),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(code, Assert.IsType<Error>(result.Value).Code);
    }

    [Fact]
    public async Task Query_ShouldReturnNoSeries_WhenProviderHasNoData()
    {
        this.Client.Json = """{"status":"success","data":{"resultType":"vector","result":[]}}""";

        Result<MetricQueryResult> result = await this._provider.QueryAsync(
            this.Connection,
            new InstantMetricQuery("up", End),
            TestContext.Current.CancellationToken
        );

        Assert.Empty(Assert.IsType<MetricQueryResult>(result.Value).Series);
    }

    protected override async Task<Error?> QueryAsync(QueryTimeRange range, CancellationToken cancellationToken) =>
        (await this._provider.QueryRangeAsync(
            this.Connection,
            new RangeMetricQuery("up", range, TimeSpan.FromSeconds(1)),
            cancellationToken
        )).Value as Error;
}

public sealed class LokiProviderTests : ProviderContractTests
{
    private readonly LokiProvider _provider;

    public LokiProviderTests()
    {
        this._provider = new LokiProvider(this.Client, Limits, TimeProvider.System);
    }

    protected override IIntegrationProvider Provider => this._provider;

    protected override string HealthyAnswer => """{"status":"success"}""";

    [Fact]
    public async Task QueryRange_ShouldRejectAnswer_WhenItHasMoreEntriesThanAskedFor()
    {
        this.Client.Json = """
            {"status":"success","data":{"resultType":"streams","result":[
              {"stream":{"service":"api"},"values":[["1","a"],["2","b"]]},
              {"stream":{"service":"db"},"values":[["3","c"],["4","d"]]}]}}
            """;

        Result<LogQueryResult> result = await this._provider.QueryRangeAsync(
            this.Connection,
            new LogQuery("{service=\"api\"}", new QueryTimeRange(End.AddHours(-1), End), 2),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ProviderErrors.QueryLimitExceeded, result.Value);
    }

    [Fact]
    public async Task QueryRange_ShouldMergeStreamsByTimeAndMarkCutResult()
    {
        this.Client.Json = """
            {"status":"success","data":{"resultType":"streams","result":[
              {"stream":{"service":"api"},"values":[["1766239200000000300","third"],["1766239200000000100","first",{"traceID":"x"}]]},
              {"stream":{"service":"db"},"values":[["1766239200000000200","second"]]}]}}
            """;

        LogQueryResult result = Assert.IsType<LogQueryResult>((await this._provider.QueryRangeAsync(
            this.Connection,
            new LogQuery("{service=\"api\"}", new QueryTimeRange(End.AddHours(-1), End), 2),
            TestContext.Current.CancellationToken
        )).Value);

        Assert.Equal("loki/api/v1/query_range", this.Client.Path);
        Assert.Equal("3", this.Client.Query["limit"]);
        Assert.Equal($"{End.ToUnixTimeSeconds()}000000000", this.Client.Query["end"]);
        Assert.Equal(["first", "second"], result.Entries.Select(x => x.Message));
        Assert.Equal("db", result.Entries[1].Labels["service"]);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddTicks(17662392000000001), result.Entries[0].Timestamp);
        Assert.True(result.IsTruncated);
    }

    [Theory]
    [InlineData("""{"resultType":"matrix","result":[]}""", "Integrations.UnsupportedResult")]
    [InlineData("""{"resultType":"streams","result":[{"stream":{},"values":[["1"]]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"streams","result":[{"stream":{},"values":[["x","m"]]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"streams","result":[{"stream":{},"values":[["99999999999999999999","m"]]}]}""", "Integrations.InvalidResponse")]
    [InlineData("""{"resultType":"streams","result":[{"stream":{"a":"1","a":"2"},"values":[]}]}""", "Integrations.InvalidResponse")]
    public async Task QueryRange_ShouldReturnError_WhenResultCannotBeUsed(string data, string code)
    {
        this.Client.Json = $$"""{"status":"success","data":{{data}}}""";

        Error? error = await this.QueryAsync(new QueryTimeRange(End.AddHours(-1), End), TestContext.Current.CancellationToken);

        Assert.Equal(code, error?.Code);
    }

    [Theory]
    [InlineData(0, "Integrations.InvalidQuery")]
    [InlineData(6, "Integrations.QueryLimitExceeded")]
    public async Task QueryRange_ShouldNotBeSent_WhenLimitIsNotAllowed(int limit, string code)
    {
        Result<LogQueryResult> result = await this._provider.QueryRangeAsync(
            this.Connection,
            new LogQuery("{a=\"b\"}", new QueryTimeRange(End.AddHours(-1), End), limit),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(code, Assert.IsType<Error>(result.Value).Code);
        Assert.Null(this.Client.Path);
    }

    protected override async Task<Error?> QueryAsync(QueryTimeRange range, CancellationToken cancellationToken) =>
        (await this._provider.QueryRangeAsync(
            this.Connection,
            new LogQuery("{service=\"api\"}", range, 5),
            cancellationToken
        )).Value as Error;
}
