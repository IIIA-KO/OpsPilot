using System.Text.RegularExpressions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Demo;

public sealed partial class StartDemoIncidentHandler
{
    private readonly DemoAccess _access;
    private readonly IDemoIncidents _incidents;
    private readonly DemoRunInvestigations _runs;

    public StartDemoIncidentHandler(DemoAccess access, IDemoIncidents incidents, DemoRunInvestigations runs)
    {
        this._access = access;
        this._incidents = incidents;
        this._runs = runs;
    }

    // \z, because $ would also accept a trailing line break.
    [GeneratedRegex(@"\A[a-z0-9-]{1,50}\z")]
    public static partial Regex IncidentId();

    public async Task<Result<DemoView>> HandleAsync(
        Guid workspaceId,
        string incidentId,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(incidentId);

        Result access = await this._access.AuthorizeAsync(
            workspaceId,
            WorkspacePermission.CreateInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (!IncidentId().IsMatch(incidentId))
        {
            return DemoErrors.IncidentNotFound;
        }

        Result<DemoState> started = await this._incidents.StartAsync(incidentId, cancellationToken);

        return started switch
        {
            DemoState state => await this._runs.ViewAsync(workspaceId, state, cancellationToken),
            Error error => error,
        };
    }
}
