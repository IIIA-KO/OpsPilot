using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Security;
using OpsPilot.Hosting.Logging;
using OpsPilot.Worker.Extensions;
using OpsPilot.Worker.Jobs;
using Serilog;

namespace OpsPilot.Worker.Tests;

internal sealed class TestWorker : IAsyncDisposable
{
    private readonly WebApplication _app;
    private bool _stopped;

    private TestWorker(WebApplication app, FakeSteps steps, LogCapture logs)
    {
        this._app = app;
        this.Steps = steps;
        this.Logs = logs;
    }

    public FakeSteps Steps { get; }

    public LogCapture Logs { get; }

    public IServiceProvider Services => this._app.Services;

    public static async Task<TestWorker> StartAsync(
        TestDatabase database,
        FakeSteps? steps = null,
        Dictionary<string, string?>? jobOptions = null,
        TimeSpan? gracePeriod = null,
        Dictionary<string, string?>? extraSettings = null,
        TimeSpan? stallTimeout = null,
        Action<IServiceCollection>? configureServices = null
    )
    {
        steps ??= new FakeSteps();
        var logs = new LogCapture();
        Dictionary<string, string?> settings = new()
        {
            ["ConnectionStrings:DefaultConnection"] = database.ApplicationConnectionString,
            ["BackgroundJobs:PollingIntervalMilliseconds"] = "50",
            ["BackgroundJobs:HeartbeatIntervalSeconds"] = "1",
            ["BackgroundJobs:LeaseDurationSeconds"] = "30",
            ["BackgroundJobs:InitialRetryDelaySeconds"] = "0",
            ["BackgroundJobs:MaximumConcurrentJobsPerWorkspace"] = "1000",
        };
        foreach ((string key, string? value) in jobOptions ?? [])
        {
            settings[$"BackgroundJobs:{key}"] = value;
        }

        foreach ((string key, string? value) in extraSettings ?? [])
        {
            settings[key] = value;
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.Configuration.AddInMemoryCollection(settings);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.ConfigureWorker();

        var timings = new WorkerTimings
        {
            GracePeriod = gracePeriod ?? TimeSpan.FromSeconds(2),
            MaintenanceInterval = TimeSpan.FromMilliseconds(100),
            MaximumPollingBackoff = TimeSpan.FromMilliseconds(500),
            LoopStallTimeout = stallTimeout ?? new WorkerTimings().LoopStallTimeout,
        };
        builder.Services.AddSingleton(timings);
        builder.Services.AddSingleton<IInvestigationSteps>(steps);
        builder.Services.AddSerilog(
            (services, configuration) =>
                configuration.WriteRedactedJson(services.GetRequiredService<SensitiveDataRedactor>(), logs),
            preserveStaticLogger: true
        );

        configureServices?.Invoke(builder.Services);

        WebApplication app = builder.Build();
        app.MapDefaultEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        return new TestWorker(app, steps, logs);
    }

    public HttpClient CreateClient()
    {
        string address = this._app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

        return new HttpClient { BaseAddress = new Uri(address) };
    }

    public Task StopAsync()
    {
        this._stopped = true;

        return this._app.StopAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (!this._stopped)
        {
            await this.StopAsync();
        }

        await this._app.DisposeAsync();
    }
}
