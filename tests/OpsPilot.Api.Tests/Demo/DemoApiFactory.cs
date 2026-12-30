using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Demo;

internal sealed record RunTimes(Guid Id, DateTimeOffset StartedAt, DateTimeOffset ReadyAt);

internal sealed class DemoApiFactory : DatabaseApiFactory
{
    public const string Symptoms = "Customers say that checkout fails.";
    public const string Cause = "The inventory database ran out of connections.";

    private readonly Dictionary<string, string?> _extra;
    private ProviderStub? _telemetry;

    public DemoApiFactory(Dictionary<string, string?>? extra = null)
    {
        this._extra = extra ?? [];
    }

    public ControllableTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public ProviderStub Telemetry => this._telemetry!;

    public RunTimes? Run { get; set; }

    public int StartStatus { get; set; } = 200;

    public Guid WorkspaceId { get; private set; }

    public string DemoPath => $"/api/v1/workspaces/{this.WorkspaceId}/demo";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<DemoApiFactory> CreateAsync(
        Dictionary<string, string?>? extra = null,
        bool prepare = true
    )
    {
        var factory = new DemoApiFactory(extra);
        await factory.InitializeAsync();
        if (prepare)
        {
            await factory.PrepareAsync();
        }

        return factory;
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        this._telemetry = new ProviderStub((request, connection, cancellationToken) =>
        {
            int status = request.StartsWith("POST", StringComparison.Ordinal) ? this.StartStatus : 200;
            if (status == 200 && request.StartsWith("POST", StringComparison.Ordinal))
            {
                this.Run = this.NewRun();
            }

            return ProviderStub.Respond(status, this.State())(request, connection, cancellationToken);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (this._telemetry is not null)
        {
            await this._telemetry.DisposeAsync();
        }
    }

    // Past the cache of the demo state.
    public void Later(TimeSpan? duration = null) => this.Time.Advance(duration ?? TimeSpan.FromSeconds(3));

    public RunTimes NewRun(TimeSpan? readyIn = null)
    {
        DateTimeOffset now = this.Time.GetUtcNow();

        return new RunTimes(Guid.NewGuid(), now.AddMinutes(-3), now + (readyIn ?? TimeSpan.FromSeconds(-1)));
    }

    public async Task PrepareAsync()
    {
        IConfigurationRoot settings = new ConfigurationBuilder().AddInMemoryCollection(this.Settings()).Build();
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton<IConfiguration>(settings)
            .AddLogging()
            .AddPersistence()
            .AddAccountAccess()
            .AddAccountProvisioning()
            .AddIntegrationAccess()
            .AddDemo()
            .AddDemoPreparation()
            .Configure<PersistenceOptions>(options => options.ConnectionString = this.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        IDemoStore store = scope.ServiceProvider.GetRequiredService<IDemoStore>();
        Result<DemoWorkspaceOwner> owner = await store.ExclusivelyAsync(
            () => scope.ServiceProvider.GetRequiredService<IDemoAccounts>().EnsureAsync(Token),
            result => result is { Value: DemoWorkspaceOwner },
            Token
        );
        this.WorkspaceId = Assert.IsType<DemoWorkspaceOwner>(owner.Value).WorkspaceId;
        foreach ((string name, string type, string url) in new[]
        {
            (DemoIdentity.PrometheusIntegration, "Prometheus", "http://prometheus:9090"),
            (DemoIdentity.LokiIntegration, "Loki", "http://loki:3100"),
        })
        {
            await this.ExecuteAsync(
                """
                INSERT INTO integrations (id, workspace_id, name, provider_type, base_url, status, configuration, created_at, updated_at)
                VALUES (gen_random_uuid(), $1, $2, $3, $4, 'Pending', '{"timeoutSeconds": 30, "serviceLabel": "service"}', now(), now())
                """,
                this.WorkspaceId,
                name,
                type,
                url
            );
        }

        if (services.GetRequiredService<DemoOptions>().IsRecorded)
        {
            Result<int> imported = await store.ExclusivelyAsync(
                () => scope.ServiceProvider.GetRequiredService<IDemoRecordingStore>().ImportAsync(Token),
                result => result is { Value: int },
                Token
            );
            Assert.IsType<int>(imported.Value);
        }
    }

    public async Task<Browser> VisitorAsync()
    {
        var browser = new Browser(this);
        await browser.RefreshTokenAsync();
        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/demo");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        await browser.RefreshTokenAsync();

        return browser;
    }

    protected override Dictionary<string, string?> Settings()
    {
        Dictionary<string, string?> settings = base.Settings();
        settings["Demo:Enabled"] = "true";
        settings["Demo:Mode"] = "Live";
        settings["Demo:IncidentServiceUrl"] = this._telemetry?.Address.ToString() ?? "http://demo-telemetry:8080";
        settings["Security:IntegrationEndpoints:AllowedHosts:0"] = "prometheus";
        settings["Security:IntegrationEndpoints:AllowedHosts:1"] = "loki";
        settings["RateLimiting:Authentication:PermitLimit"] = "10000";
        settings["RateLimiting:Demo:PermitLimit"] = "10000";
        settings["RateLimiting:DemoState:PermitLimit"] = "10000";
        foreach ((string key, string? value) in this._extra)
        {
            settings[key] = value;
        }

        return settings;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Production");
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services
            .AddSingleton<TimeProvider>(this.Time)
            .AddSingleton<IStartupFilter, PeerAddressFilter>());
    }

    private string State() =>
        JsonSerializer.Serialize(new
        {
            incidents = new[]
            {
                new
                {
                    id = "database-timeout",
                    name = "Database timeout",
                    service = "inventory-service",
                    summary = "Checkout is slow.",
                    symptoms = Symptoms,
                    whatHappens = Cause,
                    durationSeconds = 300,
                },
            },
            run = this.Run is { } run
                ? new
                {
                    id = run.Id,
                    incidentId = "database-timeout",
                    startedAt = run.StartedAt.ToString("O", CultureInfo.InvariantCulture),
                    endsAt = run.StartedAt.AddMinutes(5),
                    readyAt = run.ReadyAt,
                    from = run.StartedAt.AddMinutes(-3),
                    to = run.StartedAt.AddMinutes(3),
                }
                : null,
            nextStartAt = (DateTimeOffset?)null,
            services = new[] { new { name = "api-gateway", requestsPerMinute = 120, errorPercent = 0.5, p95Milliseconds = 180 } },
            errorLogs = new[] { new { time = DateTimeOffset.UnixEpoch, service = "api-gateway", message = "boom" } },
        });
}
