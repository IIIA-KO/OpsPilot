using System.Globalization;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Demo;

public sealed class InvestigateDemoRunHandler
{
    private readonly DemoAccess _access;
    private readonly IDemoIncidents _incidents;
    private readonly IDemoStore _store;
    private readonly DemoRunInvestigations _runs;
    private readonly IIntegrationRepository _integrations;
    private readonly CreateInvestigationHandler _create;
    private readonly TimeProvider _timeProvider;

    public InvestigateDemoRunHandler(
        DemoAccess access,
        IDemoIncidents incidents,
        IDemoStore store,
        DemoRunInvestigations runs,
        IIntegrationRepository integrations,
        CreateInvestigationHandler create,
        TimeProvider timeProvider
    )
    {
        this._access = access;
        this._incidents = incidents;
        this._store = store;
        this._runs = runs;
        this._integrations = integrations;
        this._create = create;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        Guid workspaceId,
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._access.AuthorizeAsync(
            workspaceId,
            WorkspacePermission.CreateInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        Result<DemoState> read = await this._incidents.GetStateAsync(cancellationToken);
        if (read is not DemoState state)
        {
            return (Error)read.Value!;
        }

        if (this._runs.CurrentRun(state) is not { } run || run.Id != runId)
        {
            return DemoErrors.RunNotFound;
        }

        if (state.Incidents.FirstOrDefault(x => x.Id == run.IncidentId) is not { } incident)
        {
            return DemoErrors.Unavailable;
        }

        // Most requests are for a run that is investigated already, and those need not wait for the lock.
        if (await this._runs.FindAsync(workspaceId, run.Id, cancellationToken) is { } existing)
        {
            return InvestigationDetails.FromInvestigation(existing);
        }

        return await this._store.ExclusivelyAsync(
            () => this.InvestigateAsync(workspaceId, run, incident, cancellationToken),
            result => result is { Value: InvestigationDetails },
            cancellationToken
        );
    }

    private async Task<Result<InvestigationDetails>> InvestigateAsync(
        Guid workspaceId,
        DemoRun run,
        DemoIncident incident,
        CancellationToken cancellationToken
    )
    {
        if (await this._runs.FindAsync(workspaceId, run.Id, cancellationToken) is { } existing)
        {
            return InvestigationDetails.FromInvestigation(existing);
        }

        if (this._timeProvider.GetUtcNow() < run.ReadyAt)
        {
            return DemoErrors.NotReady;
        }

        if (await this._runs.LeftTodayAsync(workspaceId, cancellationToken) == 0)
        {
            return DemoErrors.DailyLimitReached;
        }

        IReadOnlyList<Integration> integrations = await this._integrations.ListAsync(workspaceId, cancellationToken);
        Guid[] seeded =
        [
            .. integrations
                .Where(x => x.Name is DemoIdentity.PrometheusIntegration or DemoIdentity.LokiIntegration)
                .Select(x => x.Id),
        ];
        if (seeded.Length != 2)
        {
            return DemoErrors.NotPrepared;
        }

        // All of this reaches the AI, so nothing here may name the incident or the service that causes it.
        return await this._create.HandleAsync(
            new CreateInvestigationCommand(
                workspaceId,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Problem reported in the sample shop at {run.StartedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC"
                ),
                incident.Symptoms,
                run.From,
                run.To,
                seeded,
                DemoRunInvestigations.KeyOf(run.Id)
            ),
            cancellationToken
        );
    }
}
