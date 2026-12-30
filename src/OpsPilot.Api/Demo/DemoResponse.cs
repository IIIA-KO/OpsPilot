using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Demo;

internal sealed record DemoRunResponse(
    Guid Id,
    string IncidentId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndsAt,
    DateTimeOffset ReadyAt,
    Guid? InvestigationId
);

internal sealed record DemoRecordingResponse(Guid InvestigationId, string Model, DateTimeOffset RecordedAt);

internal sealed record DemoIncidentResponse(
    string Id,
    string Name,
    string Service,
    string Summary,
    string Symptoms,
    string WhatHappens,
    int DurationSeconds,
    DemoRecordingResponse? Recording
)
{
    public static DemoIncidentResponse From(DemoIncident incident, DemoRecording? recording) =>
        new(
            incident.Id,
            incident.Name,
            incident.Service,
            incident.Summary,
            incident.Symptoms,
            incident.WhatHappens,
            incident.DurationSeconds,
            recording is null
                ? null
                : new DemoRecordingResponse(recording.InvestigationId, recording.Model, recording.RecordedAt)
        );
}

internal sealed record DemoResponse(
    string Mode,
    IReadOnlyList<DemoIncidentResponse> Incidents,
    DemoRunResponse? Run,
    DateTimeOffset? NextStartAt,
    IReadOnlyList<DemoServiceHealth> Services,
    IReadOnlyList<DemoLogLine> ErrorLogs,
    int InvestigationsLeftToday
)
{
    public static DemoResponse From(DemoView view) =>
        new(
            view.Mode.ToString(),
            [
                .. view.State.Incidents.Select(incident => DemoIncidentResponse.From(
                    incident,
                    view.Recordings.FirstOrDefault(x => x.Incident.Id == incident.Id)
                )),
            ],
            view.State.Run is { } run
                ? new DemoRunResponse(
                    run.Id,
                    run.IncidentId,
                    run.StartedAt,
                    run.EndsAt,
                    run.ReadyAt,
                    view.RunInvestigationId
                )
                : null,
            view.State.NextStartAt,
            view.State.Services,
            view.State.ErrorLogs,
            view.InvestigationsLeftToday
        );
}
