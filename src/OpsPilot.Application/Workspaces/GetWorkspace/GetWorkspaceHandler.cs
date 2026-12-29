using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Workspaces.GetWorkspace;

public sealed class GetWorkspaceHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IWorkspaceRepository _workspaces;

    public GetWorkspaceHandler(
        WorkspaceAuthorization authorization,
        IWorkspaceRepository workspaces
    )
    {
        this._authorization = authorization;
        this._workspaces = workspaces;
    }

    public async Task<Result<WorkspaceDetails>> HandleAsync(
        Guid workspaceId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ViewWorkspace, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return await this._workspaces.GetAsync(workspaceId, cancellationToken) is { } workspace
            ? workspace
            : WorkspaceErrors.NotFound;
    }
}
