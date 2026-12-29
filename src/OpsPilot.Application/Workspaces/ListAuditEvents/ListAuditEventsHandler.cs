using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;

namespace OpsPilot.Application.Workspaces.ListAuditEvents;

public sealed class ListAuditEventsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IAuditEventReader _events;
    private readonly InvestigationOptions _options;

    public ListAuditEventsHandler(
        WorkspaceAuthorization authorization,
        IAuditEventReader events,
        InvestigationOptions options
    )
    {
        this._authorization = authorization;
        this._events = events;
        this._options = options;
    }

    public async Task<Result<PagedResult<AuditEventDetails>>> HandleAsync(
        Guid workspaceId,
        AuditEventFilter filter,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ViewAuditEvents, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        ArgumentNullException.ThrowIfNull(filter);

        List<Error> errors = [];
        var request = PageRequest.Read(page, pageSize, this._options, errors);
        if (filter.From > filter.To)
        {
            errors.Add(Error.Validation("General.InvalidDateRange", "'from' must not be later than 'to'."));
        }

        if (errors.Count > 0)
        {
            return new ValidationError([.. errors]);
        }

        return await this._events.ListAsync(workspaceId, filter, request, cancellationToken);
    }
}
