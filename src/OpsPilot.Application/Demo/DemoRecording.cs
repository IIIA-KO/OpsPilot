namespace OpsPilot.Application.Demo;

public sealed record DemoRecording(
    DemoIncident Incident,
    Guid InvestigationId,
    string Model,
    DateTimeOffset RecordedAt
);
