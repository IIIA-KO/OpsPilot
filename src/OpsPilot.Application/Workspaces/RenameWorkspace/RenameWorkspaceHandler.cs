using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Workspaces.RenameWorkspace;

public sealed class RenameWorkspaceHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceRepository _workspaces;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public RenameWorkspaceHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceRepository workspaces,
        IAuditWriter audit,
        IUnitOfWork unitOfWork
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._workspaces = workspaces;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
    }

    public async Task<Result<WorkspaceDetails>> HandleAsync(
        Guid workspaceId,
        string? name,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageWorkspace, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        Result<string> created = WorkspaceName.Create(name);
        if (created is not string newName)
        {
            return (Error)created.Value!;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            if (await this._workspaces.GetAsync(workspaceId, cancellationToken) is not { } workspace)
            {
                return WorkspaceErrors.NotFound;
            }

            if (workspace.Name == newName)
            {
                return workspace;
            }

            await this._workspaces.RenameAsync(workspaceId, newName, cancellationToken);
            this._audit.Add(new AuditEntry(AuditActorType.User, "Workspace.Renamed", AuditOutcome.Success)
            {
                WorkspaceId = workspaceId,
                ActorUserId = this._currentUser.UserId,
                ResourceType = "Workspace",
                ResourceId = workspaceId,
                Metadata = new Dictionary<string, string> { ["previousName"] = workspace.Name, ["name"] = newName },
            });
            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return workspace with { Name = newName };
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
