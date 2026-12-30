namespace OpsPilot.DemoTelemetry;

internal sealed record DemoState(
    IReadOnlyList<Incident> Incidents,
    IncidentRun? Run,
    DateTimeOffset? NextStartAt,
    IReadOnlyList<ServiceActivity> Services,
    IReadOnlyList<ErrorLogEntry> ErrorLogs
)
{
    public static DemoState Read(IncidentController incidents, RecentActivity activity, TimeProvider timeProvider)
    {
        (IncidentRun? run, DateTimeOffset? nextStartAt) = incidents.Current();
        (ServiceActivity[] services, ErrorLogEntry[] errorLogs) = activity.Read(timeProvider.GetUtcNow());

        return new DemoState(incidents.Incidents, run, nextStartAt, services, errorLogs);
    }
}
