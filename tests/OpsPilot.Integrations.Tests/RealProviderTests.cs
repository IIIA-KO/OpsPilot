using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Integrations.Loki;
using OpsPilot.Integrations.Prometheus;

namespace OpsPilot.Integrations.Tests;

public sealed class RealProviders : IAsyncLifetime
{
    public const string Password = "sentinel-password";

    // The bcrypt hash of Password, which Prometheus needs in its web configuration.
    public const string PasswordHash = "$2y$04$reSD.cd7MasMLzHayd6TtuZFj6AfMqY0BX19mJ4rGgU2ujRJqR58K";

    // Rules write counters that grow with time, so no second container is needed to produce metrics.
    // "both" reports under both naming schemes, "healthy" has no failures, "otel" uses only the OpenTelemetry names.
    private const string Rules = """
        groups:
        - name: telemetry
          interval: 1s
          rules:
          - {record: http_requests_total, expr: vector(time() - 1.7e9), labels: {service: both, status: "200"}}
          - {record: http_requests_total, expr: vector((time() - 1.7e9) / 2), labels: {service: both, status: "503"}}
          - {record: http_requests_total, expr: vector(time() - 1.7e9), labels: {service: healthy, status: "200"}}
          - {record: http_server_request_duration_seconds_count, expr: vector((time() - 1.7e9) * 9), labels: {service: both, http_response_status_code: "500"}}
          - {record: http_server_request_duration_seconds_count, expr: vector(time() - 1.7e9), labels: {service: otel, http_response_status_code: "500"}}
          - {record: http_server_request_duration_seconds_bucket, expr: vector(time() - 1.7e9), labels: {service: otel, le: "1"}}
          - {record: http_server_request_duration_seconds_bucket, expr: vector(time() - 1.7e9), labels: {service: otel, le: "+Inf"}}
          - {record: http_request_duration_seconds_bucket, expr: vector(time() - 1.7e9), labels: {service: both, le: "0.5"}}
          - {record: http_request_duration_seconds_bucket, expr: vector(time() - 1.7e9), labels: {service: both, le: "+Inf"}}
        """;

    private readonly IContainer _prometheus = new ContainerBuilder("prom/prometheus:v3.17.0")
        .WithPortBinding(9090, assignRandomHostPort: true)
        .WithResourceMapping(
            Encoding.UTF8.GetBytes($$"""
                global: {scrape_interval: 1s}
                scrape_configs:
                - job_name: self
                  basic_auth: {username: reader, password: {{Password}}}
                  static_configs: [{targets: ['localhost:9090']}]
                rule_files: [/etc/prometheus/rules.yml]
                """),
            FilePath.Of("/etc/prometheus/prometheus.yml")
        )
        .WithResourceMapping(Encoding.UTF8.GetBytes(Rules), FilePath.Of("/etc/prometheus/rules.yml"))
        .WithResourceMapping(
            Encoding.UTF8.GetBytes($"basic_auth_users:\n  reader: {PasswordHash}\n"),
            FilePath.Of("/etc/prometheus/web.yml")
        )
        .WithCommand("--config.file=/etc/prometheus/prometheus.yml", "--web.config.file=/etc/prometheus/web.yml")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
            request.ForPort(9090).ForPath("/-/ready").WithBasicAuthentication("reader", Password)))
        .Build();

    private readonly IContainer _loki = new ContainerBuilder("grafana/loki:3.6.24")
        .WithPortBinding(3100, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request =>
            request.ForPort(3100).ForPath("/ready")))
        .Build();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(
            this._prometheus.StartAsync(TestContext.Current.CancellationToken),
            this._loki.StartAsync(TestContext.Current.CancellationToken)
        );
    }

    public async ValueTask DisposeAsync()
    {
        await this._prometheus.DisposeAsync();
        await this._loki.DisposeAsync();
    }

    public Uri Prometheus => new($"http://127.0.0.1:{this._prometheus.GetMappedPublicPort(9090)}");

    public Uri Loki => new($"http://127.0.0.1:{this._loki.GetMappedPublicPort(3100)}");
}

public sealed class RealProviderTests : IClassFixture<RealProviders>, IDisposable
{
    private const string Password = RealProviders.Password;

    private readonly RealProviders _providers;
    private readonly TestTransport _transport = new();

    public RealProviderTests(RealProviders providers)
    {
        this._providers = providers;
    }

    public void Dispose() => this._transport.Dispose();

    [Fact]
    public async Task Prometheus_ShouldAnswerQueriesAndRejectWrongCredentials()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        var provider = new PrometheusProvider(this._transport.Client, new IntegrationLimits(), TimeProvider.System);
        IntegrationConnection connection = this.Prometheus(Password);

        Result health = await provider.CheckHealthAsync(connection, cancellationToken);
        Result wrong = await provider.CheckHealthAsync(this.Prometheus("wrong"), cancellationToken);
        Result<MetricQueryResult> rejected = await provider.QueryAsync(
            connection,
            new InstantMetricQuery("up{", DateTimeOffset.UtcNow),
            cancellationToken
        );
        MetricQueryResult up = await PollAsync(
            async () =>
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                return Assert.IsType<MetricQueryResult>((await provider.QueryRangeAsync(
                    connection,
                    new RangeMetricQuery(
                        "up{job=\"self\"}",
                        new QueryTimeRange(now.AddMinutes(-1), now),
                        TimeSpan.FromSeconds(1)
                    ),
                    cancellationToken
                )).Value);
            },
            result => result.Series.Any(x => x.Samples.Any(y => y.Value == 1))
        );

        Assert.IsType<Success>(health.Value);
        Assert.Equal(ProviderErrors.Unauthorized, Assert.IsType<Error>(wrong.Value));
        Assert.Equal(ProviderErrors.QueryRejected, Assert.IsType<Error>(rejected.Value));
        Assert.Equal("up", Assert.Single(up.Series).MetricName);
        Assert.False(up.IsTruncated);
    }

    [Fact]
    public async Task Prometheus_ShouldMarkResultAsCut_WhenThereAreMoreSeriesThanAllowed()
    {
        var provider = new PrometheusProvider(
            this._transport.Client,
            new IntegrationLimits { MaximumSeries = 2 },
            TimeProvider.System
        );

        MetricQueryResult result = await PollAsync(
            async () => Assert.IsType<MetricQueryResult>((await provider.QueryAsync(
                this.Prometheus(Password),
                new InstantMetricQuery("{job=\"self\"}", DateTimeOffset.UtcNow),
                TestContext.Current.CancellationToken
            )).Value),
            result => result.Series.Count > 0
        );

        Assert.Equal(2, result.Series.Count);
        Assert.True(result.IsTruncated);
    }

    [Theory]
    [InlineData(EvidenceSignal.RequestRate, "both=http_requests_total:some healthy=http_requests_total:some otel=http_server_request_duration_seconds_count:some")]
    [InlineData(EvidenceSignal.ErrorRate, "both=http_requests_total:some healthy=http_requests_total:none otel=http_server_request_duration_seconds_count:some")]
    [InlineData(EvidenceSignal.Latency, "both=http_request_duration_seconds:0.475 otel=http_server_request_duration_seconds:0.95")]
    public async Task Prometheus_ShouldReturnOneSeriesPerService_WhenNamingSchemesDiffer(EvidenceSignal signal, string expected)
    {
        MetricSignalResult result = await this.MetricsAsync(
            signal,
            null,
            result => string.Join(' ', result.Series.Select(Describe).Order(StringComparer.Ordinal)) == expected
        );

        Assert.False(result.IsTruncated);
        Assert.All(result.Series, x => Assert.Equal(["service"], x.Labels.Keys));
    }

    [Theory]
    [InlineData(EvidenceSignal.RequestRate)]
    [InlineData(EvidenceSignal.ErrorRate)]
    public async Task Prometheus_ShouldReturnOnlyTheNamedService(EvidenceSignal signal)
    {
        MetricSignalResult result = await this.MetricsAsync(signal, "healthy", result => result.Series.Count > 0);
        MetricSignalResult unknown = await this.MetricsAsync(signal, "quote\" and \\ slash", _ => true);

        Assert.Equal("healthy", Assert.Single(result.Series).Labels["service"]);
        Assert.Empty(unknown.Series);
    }

    [Fact]
    public async Task Loki_ShouldReturnOnlyErrorLogs()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Uri address = this._providers.Loki;
        var provider = new LokiProvider(this._transport.Client, new IntegrationLimits(), TimeProvider.System);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using var http = new HttpClient();
        using HttpResponseMessage pushed = await http.PostAsJsonAsync(
            new Uri(address, "/loki/api/v1/push"),
            new
            {
                streams = new object[]
                {
                    new { stream = new { app = "labelled", level = "error" }, values = Line(now, "it broke") },
                    new { stream = new { app = "labelled", level = "info" }, values = Line(now, "no error here") },
                    new { stream = new { app = "plain" }, values = Line(now, "Unhandled exception in checkout") },
                    new { stream = new { app = "plain" }, values = Line(now.AddMilliseconds(1), "level=info msg=\"0 errors, error budget fine\"") },
                    new { stream = new { app = "quiet" }, values = Line(now, "all fine") },
                },
            },
            cancellationToken
        );
        Assert.Equal(HttpStatusCode.NoContent, pushed.StatusCode);

        async Task<LogSignalResult> CollectAsync(string? service, EvidenceSignal signal = EvidenceSignal.ErrorLogs) =>
            Assert.IsType<LogSignalResult>((await provider.CollectAsync(
                TestTransport.Connection(address, provider: IntegrationProviderType.Loki),
                new SignalQuery(signal, "app", service, new QueryTimeRange(now.AddMinutes(-5), DateTimeOffset.UtcNow)),
                10,
                cancellationToken
            )).Value);

        LogSignalResult labelled = await PollAsync(() => CollectAsync("labelled"), result => result.Entries.Count > 0);
        LogSignalResult plain = await PollAsync(() => CollectAsync("plain"), result => result.Entries.Count > 0);
        LogSignalResult every = await CollectAsync(null);

        Assert.Equal("it broke", Assert.Single(labelled.Entries).Message);
        LogEntry unlabelled = Assert.Single(plain.Entries);
        Assert.Equal("Unhandled exception in checkout", unlabelled.Message);
        Assert.DoesNotContain("opspilot_word", unlabelled.Labels.Keys);
        Assert.Equal(
            ["Unhandled exception in checkout", "it broke"],
            every.Entries.Select(x => x.Message).Order(StringComparer.Ordinal)
        );
        Assert.Empty((await CollectAsync("quiet")).Entries);

        LogSignalResult all = await PollAsync(() => CollectAsync("labelled", EvidenceSignal.Logs), result => result.Entries.Count > 1);
        Assert.Equal(["it broke", "no error here"], all.Entries.Select(x => x.Message).Order(StringComparer.Ordinal));
        Assert.Equal("all fine", Assert.Single((await CollectAsync("quiet", EvidenceSignal.Logs)).Entries).Message);
        // Both queries must describe the same line in the same way, or it would be stored twice.
        Assert.Equal(
            labelled.Entries[0].Labels.OrderBy(x => x.Key, StringComparer.Ordinal),
            all.Entries.Single(x => x.Message == "it broke").Labels.OrderBy(x => x.Key, StringComparer.Ordinal)
        );
        LogEntry sameUnlabelled = Assert.Single(
            (await CollectAsync("plain", EvidenceSignal.Logs)).Entries, x => x.Message == unlabelled.Message);
        Assert.Equal(
            unlabelled.Labels.OrderBy(x => x.Key, StringComparer.Ordinal),
            sameUnlabelled.Labels.OrderBy(x => x.Key, StringComparer.Ordinal)
        );
        Assert.Empty((await CollectAsync("quote\" and \\ slash", EvidenceSignal.Logs)).Entries);
        Assert.Empty((await CollectAsync("quote\" and \\ slash")).Entries);
    }

    [Fact]
    public async Task Loki_ShouldReturnPushedLinesInOrder()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Uri address = this._providers.Loki;
        var provider = new LokiProvider(this._transport.Client, new IntegrationLimits(), TimeProvider.System);
        IntegrationConnection connection = TestTransport.Connection(address, provider: IntegrationProviderType.Loki);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using var http = new HttpClient();
        using HttpResponseMessage pushed = await http.PostAsJsonAsync(
            new Uri(address, "/loki/api/v1/push"),
            new { streams = new[] { Stream("api", now, "first", "third"), Stream("db", now.AddMilliseconds(1), "second") } },
            cancellationToken
        );
        Assert.Equal(HttpStatusCode.NoContent, pushed.StatusCode);

        async Task<LogQueryResult> QueryAsync(int limit) =>
            Assert.IsType<LogQueryResult>((await provider.QueryRangeAsync(
                connection,
                new LogQuery("{service=~\"api|db\"}", new QueryTimeRange(now.AddMinutes(-5), now.AddMinutes(1)), limit),
                cancellationToken
            )).Value);

        LogQueryResult all = await PollAsync(() => QueryAsync(10), result => result.Entries.Count == 3);
        LogQueryResult cut = await QueryAsync(2);
        Result<LogQueryResult> rejected = await provider.QueryRangeAsync(
            connection,
            new LogQuery("{service=", new QueryTimeRange(now.AddMinutes(-5), now), 10),
            cancellationToken
        );

        Assert.IsType<Success>((await provider.CheckHealthAsync(connection, cancellationToken)).Value);
        Assert.Equal(["first", "second", "third"], all.Entries.Select(x => x.Message));
        Assert.Equal("db", all.Entries[1].Labels["service"]);
        Assert.False(all.IsTruncated);
        Assert.Equal(["first", "second"], cut.Entries.Select(x => x.Message));
        Assert.True(cut.IsTruncated);
        Assert.Equal(ProviderErrors.QueryRejected, Assert.IsType<Error>(rejected.Value));
    }

    private async Task<MetricSignalResult> MetricsAsync(
        EvidenceSignal signal,
        string? service,
        Func<MetricSignalResult, bool> isReady
    )
    {
        var provider = new PrometheusProvider(this._transport.Client, new IntegrationLimits(), TimeProvider.System);

        return await PollAsync(
            async () =>
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                return Assert.IsType<MetricSignalResult>((await provider.CollectAsync(
                    this.Prometheus(Password),
                    new SignalQuery(signal, "service", service, new QueryTimeRange(now.AddSeconds(-15), now)),
                    TestContext.Current.CancellationToken
                )).Value);
            },
            isReady
        );
    }

    // A rate needs five minutes of samples to reach its real value. A latency is a ratio, so it is exact at once.
    private static string Describe(MetricSeries series)
    {
        double value = series.Samples.Where(x => double.IsFinite(x.Value)).Select(x => x.Value).DefaultIfEmpty().Max();
        string text = series.MetricName?.EndsWith("_seconds", StringComparison.Ordinal) == true
            ? Math.Round(value, 3).ToString(CultureInfo.InvariantCulture)
            : value > 0 ? "some" : "none";

        return $"{series.Labels["service"]}={series.MetricName}:{text}";
    }

    private static string[][] Line(DateTimeOffset time, string text) =>
        [[$"{time.ToUnixTimeMilliseconds()}000000", text]];

    private IntegrationConnection Prometheus(string password) =>
        TestTransport.Connection(
            this._providers.Prometheus,
            IntegrationCredentials.Basic("reader", password)
        );

    private static object Stream(string service, DateTimeOffset start, params string[] lines) =>
        new
        {
            stream = new { service },
            values = lines.Select((line, index) =>
                new[] { $"{start.AddMilliseconds(index * 2).ToUnixTimeMilliseconds()}000000", line }),
        };

    private static async Task<T> PollAsync<T>(Func<Task<T>> query, Func<T, bool> isReady)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            T result = await query();
            if (isReady(result))
            {
                return result;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), limit.Token);
        }
    }
}
