using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.ListInvestigations;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Api.Investigations;

internal sealed class ListInvestigations : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/investigations", HandleAsync)
            .WithTags(Tags.Investigations)
            .WithName("ListInvestigations")
            .WithSummary("List investigations in a workspace.")
            .Produces<PagedResponse<InvestigationSummaryResponse>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        [AsParameters] Request request,
        ListInvestigationsHandler handler,
        CancellationToken cancellationToken
    )
    {
        List<Error> errors = [];

        HashSet<InvestigationStatus> statuses = [];
        if (request.Status is { } status)
        {
            if (InvestigationStatusMapping.FromApi(status) is { } mapped)
            {
                statuses.UnionWith(mapped);
            }
            else
            {
                errors.Add(
                    Error.Validation(
                        "General.InvalidStatus",
                        "Status must be one of pending, running, completed, failed or cancelled."
                    )
                );
            }
        }

        InvestigationSortField? sortBy = request.SortBy?.ToUpperInvariant() switch
        {
            null or "CREATEDAT" => InvestigationSortField.CreatedAt,
            "TITLE" => InvestigationSortField.Title,
            _ => null,
        };
        if (sortBy is null)
        {
            errors.Add(Error.Validation("General.InvalidSortField", "sortBy must be createdAt or title."));
        }

        bool? descending = request.SortOrder?.ToUpperInvariant() switch
        {
            null => sortBy is not InvestigationSortField.Title,
            "ASC" => false,
            "DESC" => true,
            _ => null,
        };
        if (descending is null)
        {
            errors.Add(Error.Validation("General.InvalidSortOrder", "sortOrder must be asc or desc."));
        }

        if (errors.Count > 0 || sortBy is not { } sortField || descending is not { } sortDescending)
        {
            return ApiResult.Problem(new ValidationError([.. errors]));
        }

        Result<PagedResult<InvestigationDetails>> result = await handler.HandleAsync(
            new ListInvestigationsQuery(
                workspaceId,
                statuses,
                request.Search,
                request.From,
                request.To,
                sortField,
                sortDescending,
                request.Page,
                request.PageSize
            ),
            cancellationToken
        );

        return result switch
        {
            PagedResult<InvestigationDetails> page => Results.Ok(
                new PagedResponse<InvestigationSummaryResponse>(
                    [.. page.Items.Select(InvestigationSummaryResponse.From)],
                    page.Page,
                    page.PageSize,
                    page.TotalCount
                )
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(
        string? Status,
        string? Search,
        DateTimeOffset? From,
        DateTimeOffset? To,
        int? Page,
        int? PageSize,
        string? SortBy,
        string? SortOrder
    );
}
