using Microsoft.Extensions.Options;

namespace OpsPilot.DemoTelemetry;

internal sealed record IncidentRun(
    Guid Id,
    string IncidentId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndsAt,
    DateTimeOffset ReadyAt,
    DateTimeOffset From,
    DateTimeOffset To
);

internal enum StartResult
{
    Started,
    UnknownIncident,
    Busy,
}

internal sealed partial class IncidentController
{
    private static readonly TimeSpan CollectionDelay = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly IncidentOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IncidentController> _logger;
    private IncidentRun? _run;
    private bool _endReported;

    public IncidentController(
        IOptions<IncidentOptions> options,
        TimeProvider timeProvider,
        ILogger<IncidentController> logger
    )
    {
        this._options = options.Value;
        this._timeProvider = timeProvider;
        this._logger = logger;
        this.Incidents = Catalogue.Incidents(this._options.DurationSeconds);
    }

    public IReadOnlyList<Incident> Incidents { get; }

    public StartResult Start(string incidentId)
    {
        if (!this.Incidents.Any(x => x.Id == incidentId))
        {
            return StartResult.UnknownIncident;
        }

        lock (this._gate)
        {
            DateTimeOffset now = this._timeProvider.GetUtcNow();
            if (this.NextStartAt(now) is not null)
            {
                return StartResult.Busy;
            }

            this.ReportEndLocked(now);
            DateTimeOffset to = now.AddSeconds(this._options.ReadySeconds);
            this._run = new IncidentRun(
                Guid.NewGuid(),
                incidentId,
                now,
                now.AddSeconds(this._options.DurationSeconds),
                to + CollectionDelay,
                now.AddSeconds(-this._options.LeadSeconds),
                to
            );
            this._endReported = false;
            this.LogStarted(incidentId, this._run.Id, this._run.EndsAt);
        }

        return StartResult.Started;
    }

    public void Stop()
    {
        lock (this._gate)
        {
            DateTimeOffset now = this._timeProvider.GetUtcNow();
            if (this._run is { } run && now < run.EndsAt)
            {
                this._run = run with { EndsAt = now };
                this.ReportEndLocked(now);
            }
        }
    }

    public void ReportEnd()
    {
        lock (this._gate)
        {
            this.ReportEndLocked(this._timeProvider.GetUtcNow());
        }
    }

    public ActiveIncident? Schedule()
    {
        lock (this._gate)
        {
            // Effects that build up over time do so within the part of the run that an investigation reads.
            return this._run is { } run
                ? new ActiveIncident(run.IncidentId, run.StartedAt, run.EndsAt, run.To - run.StartedAt)
                : null;
        }
    }

    public (IncidentRun? Run, DateTimeOffset? NextStartAt) Current()
    {
        lock (this._gate)
        {
            return (this._run, this.NextStartAt(this._timeProvider.GetUtcNow()));
        }
    }

    private DateTimeOffset? NextStartAt(DateTimeOffset now)
    {
        if (this._run is not { } run)
        {
            return null;
        }

        DateTimeOffset next = run.EndsAt.AddSeconds(this._options.QuietSeconds);

        return now < run.EndsAt || now < next ? next : null;
    }

    private void ReportEndLocked(DateTimeOffset now)
    {
        if (this._run is { } run && !this._endReported && now >= run.EndsAt)
        {
            this._endReported = true;
            this.LogEnded(run.IncidentId, run.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Incident {IncidentId} started (run {RunId}), ends at {EndsAt:O}")]
    private partial void LogStarted(string incidentId, Guid runId, DateTimeOffset endsAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Incident {IncidentId} ended (run {RunId})")]
    private partial void LogEnded(string incidentId, Guid runId);
}
