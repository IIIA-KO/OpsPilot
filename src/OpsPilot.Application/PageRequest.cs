using OpsPilot.Application.Investigations;
using OpsPilot.Domain;

namespace OpsPilot.Application;

public sealed record PageRequest(int Page, int PageSize)
{
    public int Skip(int totalCount) => (int)Math.Min((this.Page - 1L) * this.PageSize, totalCount);

    public static PageRequest Read(int? page, int? pageSize, InvestigationOptions options, ICollection<Error> errors)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(errors);

        var request = new PageRequest(page ?? 1, pageSize ?? options.DefaultPageSize);
        if (request.Page < 1 || request.Page > options.MaximumPage)
        {
            errors.Add(Error.Validation("General.InvalidPage", $"Page must be between 1 and {options.MaximumPage}."));
        }

        if (request.PageSize < 1 || request.PageSize > options.MaximumPageSize)
        {
            errors.Add(Error.Validation("General.InvalidPageSize", $"Page size must be between 1 and {options.MaximumPageSize}."));
        }

        return request;
    }
}
