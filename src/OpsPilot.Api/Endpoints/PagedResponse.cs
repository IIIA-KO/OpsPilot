using OpsPilot.Application;

namespace OpsPilot.Api.Endpoints;

internal sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public static PagedResponse<T> From<TItem>(PagedResult<TItem> page, Func<TItem, T> map) =>
        new([.. page.Items.Select(map)], page.Page, page.PageSize, page.TotalCount);
}
