using System.Net;
using System.Net.Http.Json;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using OpsPilot.Domain;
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

    private readonly IContainer _prometheus = new ContainerBuilder("prom/prometheus:v3.17.0")
        .WithPortBinding(9090, assignRandomHostPort: true)
        .WithResourceMapping(
            Encoding.UTF8.GetBytes($$"""
                global: {scrape_interval: 1s}
                scrape_configs:
                - job_name: self
                  basic_auth: {username: reader, password: {{Password}}}
                  static_configs: [{targets: ['localhost:9090']}]
                """),
            FilePath.Of("/etc/prometheus/prometheus.yml")
        )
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
