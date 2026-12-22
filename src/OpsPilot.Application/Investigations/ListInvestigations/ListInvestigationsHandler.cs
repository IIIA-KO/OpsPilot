using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ListInvestigations;

public sealed class ListInvestigationsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _repository;
    private readonly InvestigationOptions _options;

    public ListInvestigationsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository repository,
        InvestigationOptions options
    )
    {
        this._authorization = authorization;
        this._repository = repository;
        this._options = options;
    }

    public async Task<Result<PagedResult<InvestigationDetails>>> HandleAsync(
        ListInvestigationsQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        Result access = await this._authorization.AuthorizeAsync(
            query.WorkspaceId,
            WorkspacePermission.ViewInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        int page = query.Page ?? 1;
        int pageSize = query.PageSize ?? this._options.DefaultPageSize;
        string? search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();

        List<Error> errors = [];
        if (page < 1 || page > this._options.MaximumPage)
        {
            errors.Add(ListErrors.InvalidPage(this._options.MaximumPage));
        }

        if (pageSize < 1 || pageSize > this._options.MaximumPageSize)
        {
            errors.Add(ListErrors.InvalidPageSize(this._options.MaximumPageSize));
        }

        if (search?.Length > this._options.MaximumSearchLength)
        {
            errors.Add(ListErrors.SearchTooLong(this._options.MaximumSearchLength));
        }

        if (search?.Contains('\0') == true)
        {
            errors.Add(ListErrors.InvalidSearch);
        }

        if (query.CreatedFrom > query.CreatedTo)
        {
            errors.Add(ListErrors.InvalidCreatedRange);
        }

        if (errors.Count > 0)
        {
            return new ValidationError([.. errors]);
        }

        var filter = new InvestigationListFilter(
            query.Statuses,
            search,
            query.CreatedFrom,
            query.CreatedTo,
            query.SortBy,
            query.Descending,
            page,
            pageSize
        );

        PagedResult<Investigation> investigations = await this._repository.ListAsync(
            query.WorkspaceId,
            filter,
            cancellationToken
        );

        return new PagedResult<InvestigationDetails>(
            [.. investigations.Items.Select(InvestigationDetails.FromInvestigation)],
            investigations.Page,
            investigations.PageSize,
            investigations.TotalCount
        );
    }
}
