namespace OpsPilot.DemoTelemetry;

internal sealed record DemoRequest(
    DateTimeOffset Time,
    string Service,
    string Method,
    string Route,
    int Status,
    TimeSpan Duration,
    string TraceId
);

internal sealed partial class TrafficGenerator : BackgroundService
{
    private const int RequestsPerSecond = 5;

    private static readonly (string Service, string Method, string Route)[] Endpoints =
    [
        ("api-gateway", "GET", "/orders"),
        ("api-gateway", "POST", "/orders"),
        ("orders-service", "GET", "/orders/{id}"),
        ("orders-service", "POST", "/orders"),
        ("authentication-service", "POST", "/token"),
        ("inventory-service", "GET", "/stock/{id}"),
    ];

    private readonly DemoMetrics _metrics;
    private readonly LokiWriter _logs;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TrafficGenerator> _logger;

    // A fixed seed gives the same traffic after every start.
    private readonly Random _random = new(20261225);

    public TrafficGenerator(
        DemoMetrics metrics,
        LokiWriter logs,
        TimeProvider timeProvider,
        ILogger<TrafficGenerator> logger
    )
    {
        this._metrics = metrics;
        this._logs = logs;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), this._timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            DateTimeOffset now = this._timeProvider.GetUtcNow();
            DemoRequest[] requests = [.. Enumerable.Range(0, RequestsPerSecond).Select(i => this.Next(now.AddMilliseconds(i)))];
            foreach (DemoRequest request in requests)
            {
                this._metrics.Record(request);
            }

            try
            {
                await this._logs.WriteAsync(requests, stoppingToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                && !stoppingToken.IsCancellationRequested)
            {
                this.LogLokiUnavailable(exception.Message);
            }
        }
    }

    private DemoRequest Next(DateTimeOffset time)
    {
        (string service, string method, string route) = Endpoints[this._random.Next(Endpoints.Length)];
        int status = this._random.Next(100) switch
        {
            0 => 500,
            1 or 2 => 404,
            _ => 200,
        };
        var duration = TimeSpan.FromMilliseconds(20 + (this._random.NextDouble() * (status == 500 ? 1500 : 150)));
        byte[] trace = new byte[16];
        this._random.NextBytes(trace);

        return new DemoRequest(time, service, method, route, status, duration, Convert.ToHexStringLower(trace));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Logs were not sent to Loki: {Reason}")]
    private partial void LogLokiUnavailable(string reason);
}
