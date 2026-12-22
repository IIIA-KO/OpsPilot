using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.ListInvestigations;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Investigations;

public sealed class ListInvestigationsHandlerTests
{
    [Fact]
    public async Task Handle_ShouldApplyDefaultPageSizeAndTrimSearch()
    {
        var harness = new ApplicationHarness { Options = new InvestigationOptions { DefaultPageSize = 7 } };
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);

        Result<PagedResult<InvestigationDetails>> result = await harness
            .ListHandler()
            .HandleAsync(Query(workspaceId, search: "  latency  "), CancellationToken.None);

        Assert.IsType<PagedResult<InvestigationDetails>>(result.Value);
        Assert.Equal(1, harness.Repository.LastFilter?.Page);
        Assert.Equal(7, harness.Repository.LastFilter?.PageSize);
        Assert.Equal("latency", harness.Repository.LastFilter?.Search);
    }

    [Theory]
    [InlineData(0, 20, "General.InvalidPage")]
    [InlineData(10001, 20, "General.InvalidPage")]
    [InlineData(21474838, 100, "General.InvalidPage")]
    [InlineData(1, 0, "General.InvalidPageSize")]
    [InlineData(1, 101, "General.InvalidPageSize")]
    public async Task Handle_ShouldReturnError_WhenPagingIsOutOfRange(int page, int pageSize, string expectedCode)
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);

        Result<PagedResult<InvestigationDetails>> result = await harness
            .ListHandler()
            .HandleAsync(Query(workspaceId, page: page, pageSize: pageSize), CancellationToken.None);

        Assert.Equal(expectedCode, Assert.Single(Assert.IsType<ValidationError>(result.Value).Errors).Code);
        Assert.Null(harness.Repository.LastFilter);
    }

    [Fact]
    public async Task Handle_ShouldReturnError_WhenSearchIsTooLong()
    {
        var harness = new ApplicationHarness { Options = new InvestigationOptions { MaximumSearchLength = 5 } };
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);

        Result<PagedResult<InvestigationDetails>> result = await harness
            .ListHandler()
            .HandleAsync(Query(workspaceId, search: "123456"), CancellationToken.None);

        Assert.Equal("General.SearchTooLong", Assert.Single(Assert.IsType<ValidationError>(result.Value).Errors).Code);
    }

    [Fact]
    public async Task Handle_ShouldReturnError_WhenSearchContainsNul()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);

        Result<PagedResult<InvestigationDetails>> result = await harness
            .ListHandler()
            .HandleAsync(Query(workspaceId, search: "a\0b"), CancellationToken.None);

        Assert.Equal("General.InvalidSearch", Assert.Single(Assert.IsType<ValidationError>(result.Value).Errors).Code);
    }

    [Fact]
    public async Task Handle_ShouldReturnError_WhenCreatedFromIsAfterTo()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);
        ListInvestigationsQuery query = Query(workspaceId) with
        {
            CreatedFrom = ApplicationHarness.Now,
            CreatedTo = ApplicationHarness.Now.AddDays(-1),
        };

        Result<PagedResult<InvestigationDetails>> result = await harness.ListHandler().HandleAsync(query, CancellationToken.None);

        Assert.Equal("General.InvalidDateRange", Assert.Single(Assert.IsType<ValidationError>(result.Value).Errors).Code);
    }

    [Fact]
    public async Task Handle_ShouldReturnWorkspaceNotFound_WhenUserIsNotMember()
    {
        var harness = new ApplicationHarness();

        Result<PagedResult<InvestigationDetails>> result = await harness
            .ListHandler()
            .HandleAsync(Query(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    private static ListInvestigationsQuery Query(Guid workspaceId, string? search = null, int? page = null, int? pageSize = null) =>
        new(
            workspaceId,
            new HashSet<InvestigationStatus>(),
            search,
            null,
            null,
            InvestigationSortField.CreatedAt,
            true,
            page,
            pageSize
        );
}
