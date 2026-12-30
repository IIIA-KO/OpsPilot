using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpsPilot.DemoTelemetry;
using OpsPilot.Testing;

namespace OpsPilot.Demo.Tests;

public sealed class EndpointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Incidents_ShouldListTheSixIncidentsWithoutARun_WhenNoneStarted()
    {
        using var shop = new Shop();
        using HttpClient client = shop.CreateClient();

        using var state = JsonDocument.Parse(await client.GetStringAsync(new Uri("/incidents", UriKind.Relative), Token));

        JsonElement root = state.RootElement;
        Assert.Equal(["incidents", "run", "nextStartAt", "services", "errorLogs"], Names(root));
        Assert.Equal(JsonValueKind.Null, root.GetProperty("run").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("nextStartAt").ValueKind);
        Assert.Equal(
            [
                "latency-spike", "http-5xx-spike", "database-timeout", "dependency-failure", "queue-backlog",
                "resource-saturation",
            ],
            root.GetProperty("incidents").EnumerateArray().Select(x => x.GetProperty("id").GetString())
        );
        Assert.Equal(
            ["id", "name", "service", "summary", "symptoms", "whatHappens", "durationSeconds"],
            Names(root.GetProperty("incidents")[0])
        );
        Assert.Equal(
            ["name", "requestsPerMinute", "errorPercent", "p95Milliseconds"],
            Names(root.GetProperty("services")[0])
        );
        Assert.Equal(6, root.GetProperty("services").GetArrayLength());
    }

    [Fact]
    public async Task Start_ShouldAnswerWithTheRun_AndRefuseAnotherOneUntilTheQuietTimeHasPassed()
    {
        using var shop = new Shop();
        using HttpClient client = shop.CreateClient();

        using HttpResponseMessage started = await Post(client, "/incidents/database-timeout/start");
        using HttpResponseMessage second = await Post(client, "/incidents/latency-spike/start");
        using HttpResponseMessage unknown = await Post(client, "/incidents/disk-full/start");
        using HttpResponseMessage stopped = await Post(client, "/incidents/stop");
        shop.Time.Advance(TimeSpan.FromSeconds(4));
        using HttpResponseMessage quiet = await Post(client, "/incidents/latency-spike/start");
        shop.Time.Advance(TimeSpan.FromSeconds(1));
        using HttpResponseMessage again = await Post(client, "/incidents/latency-spike/start");

        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var state = JsonDocument.Parse(await started.Content.ReadAsStringAsync(Token));
        JsonElement run = state.RootElement.GetProperty("run");
        Assert.Equal(["id", "incidentId", "startedAt", "endsAt", "readyAt", "from", "to"], Names(run));
        Assert.Equal("database-timeout", run.GetProperty("incidentId").GetString());
        Assert.Equal(TimeSpan.Zero, run.GetProperty("startedAt").GetDateTimeOffset().Offset);
        Assert.Equal(20, state.RootElement.GetProperty("incidents")[0].GetProperty("durationSeconds").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, stopped.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, quiet.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task MetricsAndHealth_ShouldAnswer()
    {
        using var shop = new Shop();
        using HttpClient client = shop.CreateClient();

        string metrics = await client.GetStringAsync(new Uri("/metrics", UriKind.Relative), Token);
        using HttpResponseMessage health = await client.GetAsync(new Uri("/health", UriKind.Relative), Token);

        Assert.Contains("# TYPE http_requests_total counter", metrics, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenReadySecondsIsAboveTheDuration()
    {
        string[] arguments =
        [
            "--urls=http://127.0.0.1:0",
            "--Incidents:DurationSeconds=20",
            "--Incidents:ReadySeconds=21",
        ];

        // WebApplicationFactory races the application's own startup failure, so this runs the real entry point.
        await Assert.ThrowsAsync<OptionsValidationException>(() =>
            Task.Run(
                () => typeof(Program).Assembly.EntryPoint!.Invoke(
                    null,
                    BindingFlags.DoNotWrapExceptions,
                    null,
                    [arguments],
                    null
                ),
                Token
            ).WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    private static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(x => x.Name);

    private static Task<HttpResponseMessage> Post(HttpClient client, string path) =>
        client.PostAsync(new Uri(path, UriKind.Relative), null, Token);

    private sealed class Shop : WebApplicationFactory<Program>
    {
        public ControllableTimeProvider Time { get; } =
            new(new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Incidents:DurationSeconds", "20");
            builder.UseSetting("Incidents:ReadySeconds", "10");
            builder.UseSetting("Incidents:LeadSeconds", "10");
            builder.UseSetting("Incidents:QuietSeconds", "5");
            builder.ConfigureLogging(x => x.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(this.Time);
                services.AddHttpClient<LokiWriter>().ConfigurePrimaryHttpMessageHandler(() => new NoLoki());
            });
        }
    }

    private sealed class NoLoki : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    }
}
