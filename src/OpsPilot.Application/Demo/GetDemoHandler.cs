using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Demo;

public sealed class GetDemoHandler
{
    private readonly DemoAccess _access;
    private readonly IDemoIncidents _incidents;
    private readonly DemoRunInvestigations _runs;
    private readonly IDemoRecordings _recordings;
    private readonly DemoOptions _options;

    public GetDemoHandler(
        DemoAccess access,
        IDemoIncidents incidents,
        DemoRunInvestigations runs,
        IDemoRecordings recordings,
        DemoOptions options
    )
    {
        this._access = access;
        this._incidents = incidents;
        this._runs = runs;
        this._recordings = recordings;
        this._options = options;
    }

    public async Task<Result<DemoView>> HandleAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        Result access = await this._access.AuthorizeAsync(
            workspaceId,
            WorkspacePermission.ViewWorkspace,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (this._options.IsRecorded)
        {
            IReadOnlyList<DemoRecording> recordings = this._recordings.List;

            return new DemoView(
                DemoMode.Recorded,
                new DemoState([.. recordings.Select(x => x.Incident)], null, null, [], []),
                recordings,
                null,
                0
            );
        }

        Result<DemoState> read = await this._incidents.GetStateAsync(cancellationToken);

        return read switch
        {
            DemoState state => await this._runs.ViewAsync(workspaceId, state, cancellationToken),
            Error error => error,
        };
    }
}
