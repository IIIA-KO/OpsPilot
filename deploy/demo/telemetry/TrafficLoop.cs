namespace OpsPilot.DemoTelemetry;

internal sealed partial class TrafficLoop : BackgroundService
{
    // A fixed seed gives the same traffic after every start.
    private const int Seed = 20261225;

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    private readonly TrafficEngine _engine = new(Seed);
    private readonly IncidentController _incidents;
    private readonly DemoMetrics _metrics;
    private readonly RecentActivity _activity;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TrafficLoop> _logger;

    public TrafficLoop(
        IncidentController incidents,
        DemoMetrics metrics,
        RecentActivity activity,
        IServiceScopeFactory scopes,
        TimeProvider timeProvider,
        ILogger<TrafficLoop> logger
    )
    {
        this._incidents = incidents;
        this._metrics = metrics;
        this._activity = activity;
        this._scopes = scopes;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            this._incidents.ReportEnd();
            IReadOnlyList<TrafficEvent> events =
                this._engine.Advance(this._timeProvider.GetUtcNow(), this._incidents.Schedule());
            this._metrics.Apply(events);
            this._activity.Apply(events);
            await this.SendLogsAsync([.. events.OfType<LogLine>()], stoppingToken);
            await Task.Delay(Interval, this._timeProvider, stoppingToken);
        }
    }

    private async Task SendLogsAsync(LogLine[] lines, CancellationToken cancellationToken)
    {
        if (lines.Length == 0)
        {
            return;
        }

        try
        {
            using IServiceScope scope = this._scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<LokiWriter>().WriteAsync(lines, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            this.LogLokiUnavailable(exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Logs were not sent to Loki: {Reason}")]
    private partial void LogLokiUnavailable(string reason);
}
