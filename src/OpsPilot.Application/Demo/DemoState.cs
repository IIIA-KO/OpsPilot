namespace OpsPilot.Application.Demo;

public sealed record DemoIncident(
    string Id,
    string Name,
    string Service,
    string Summary,
    string Symptoms,
    string WhatHappens,
    int DurationSeconds
);

public sealed record DemoRun(
    Guid Id,
    string IncidentId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndsAt,
    DateTimeOffset ReadyAt,
    DateTimeOffset From,
    DateTimeOffset To
);

public sealed record DemoServiceHealth(string Name, double RequestsPerMinute, double ErrorPercent, double P95Milliseconds);

public sealed record DemoLogLine(DateTimeOffset Time, string Service, string Message);

public sealed record DemoState(
    IReadOnlyList<DemoIncident> Incidents,
    DemoRun? Run,
    DateTimeOffset? NextStartAt,
    IReadOnlyList<DemoServiceHealth> Services,
    IReadOnlyList<DemoLogLine> ErrorLogs
);

public sealed record DemoView(
    DemoMode Mode,
    DemoState State,
    IReadOnlyList<DemoRecording> Recordings,
    Guid? RunInvestigationId,
    int InvestigationsLeftToday
);
