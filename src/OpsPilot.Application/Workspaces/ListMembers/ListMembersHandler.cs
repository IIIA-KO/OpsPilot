using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;

namespace OpsPilot.Application.Workspaces.ListMembers;

public sealed class ListMembersHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IWorkspaceMembers _members;
    private readonly InvestigationOptions _options;

    public ListMembersHandler(
        WorkspaceAuthorization authorization,
        IWorkspaceMembers members,
        InvestigationOptions options
    )
    {
        this._authorization = authorization;
        this._members = members;
        this._options = options;
    }

    public async Task<Result<PagedResult<WorkspaceMember>>> HandleAsync(
        Guid workspaceId,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        List<Error> errors = [];
        var request = PageRequest.Read(page, pageSize, this._options, errors);
        if (errors.Count > 0)
        {
            return new ValidationError([.. errors]);
        }

        return await this._members.ListAsync(workspaceId, request, cancellationToken);
    }
}
