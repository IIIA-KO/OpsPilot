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

internal sealed record DemoResponse(
    IReadOnlyList<DemoIncident> Incidents,
    DemoRunResponse? Run,
    DateTimeOffset? NextStartAt,
    IReadOnlyList<DemoServiceHealth> Services,
    IReadOnlyList<DemoLogLine> ErrorLogs,
    int InvestigationsLeftToday
)
{
    public static DemoResponse From(DemoView view) =>
        new(
            view.State.Incidents,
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
