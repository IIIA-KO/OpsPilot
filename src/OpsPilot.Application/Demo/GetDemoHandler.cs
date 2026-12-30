using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Demo;

public sealed class GetDemoHandler
{
    private readonly DemoAccess _access;
    private readonly IDemoIncidents _incidents;
    private readonly DemoRunInvestigations _runs;

    public GetDemoHandler(DemoAccess access, IDemoIncidents incidents, DemoRunInvestigations runs)
    {
        this._access = access;
        this._incidents = incidents;
        this._runs = runs;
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

        Result<DemoState> read = await this._incidents.GetStateAsync(cancellationToken);

        return read switch
        {
            DemoState state => await this._runs.ViewAsync(workspaceId, state, cancellationToken),
            Error error => error,
        };
    }
}
