namespace OpsPilot.DemoTelemetry;

internal sealed class IncidentOptions
{
    public const string Section = "Incidents";

    public int DurationSeconds { get; set; } = 300;

    public int ReadySeconds { get; set; } = 180;

    public int LeadSeconds { get; set; } = 180;

    public int QuietSeconds { get; set; } = 480;

    // A longer ready or lead time would put more error lines into one investigated range than a collection reads.
    public bool IsValid() =>
        this.DurationSeconds is >= 5 and <= 900
        && this.ReadySeconds is >= 1 and <= 240
        && this.ReadySeconds <= this.DurationSeconds
        && this.LeadSeconds is >= 1 and <= 300
        && this.QuietSeconds is >= 0 and <= 3600;
}
