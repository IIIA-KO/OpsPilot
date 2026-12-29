using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class InvestigationRepositoryTests : DatabaseTest
{
    [Fact]
    public async Task Get_ShouldReturnEqualInvestigation_WhenStoredWithOffsets()
    {
        var offset = TimeSpan.FromHours(2);
        InvestigationDetails created = Assert.IsType<InvestigationDetails>((await this.Host.CreateAsync(
            from: new DateTimeOffset(2026, 12, 20, 15, 0, 0, offset),
            to: new DateTimeOffset(2026, 12, 20, 16, 0, 0, offset).AddTicks(17)
        )).Value);

        Investigation loaded = await this.Host.InvestigationAsync(created.Id);

        var details = InvestigationDetails.FromInvestigation(loaded);
        Assert.Equal([TestIntegrations.IdFor(TestHost.WorkspaceOne)], details.IntegrationIds);
        Assert.Equal(created.IntegrationIds, details.IntegrationIds);
        Assert.Equal(created, details with { IntegrationIds = created.IntegrationIds });
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 13, 0, 0, TimeSpan.Zero), loaded.TimeRange.From);
        Assert.Equal(TimeSpan.Zero, loaded.TimeRange.From.Offset);
        Assert.Equal(loaded.CreatedAt, loaded.UpdatedAt);
        Assert.Equal(TestHost.Alice, loaded.CreatedByUserId);
        Assert.Null(loaded.Failure);
    }

    [Fact]
    public async Task Save_ShouldPersistFailureAndClearIt_WhenRetried()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ => Task.FromResult<OpsPilot.Domain.Result>(
            OpsPilot.Domain.Error.Failure("Steps.Broken", "The step failed."));
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Investigation failed = await this.Host.InvestigationAsync(id);
        Assert.Equal(new InvestigationFailure("Steps.Broken", "The step failed."), failed.Failure);

        await this.Host.RetryAsync(id);

        Assert.Null((await this.Host.InvestigationAsync(id)).Failure);
    }

    [Fact]
    public async Task Repository_ShouldNotReturnInvestigationsOfAnotherWorkspace()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;

        Investigation? other = await this.Host.RunAsync((IInvestigationRepository repository) =>
            repository.GetAsync(TestHost.WorkspaceTwo, id, TestContext.Current.CancellationToken));
        PagedResult<Investigation> list = await this.ListAsync(Filter(), TestHost.WorkspaceTwo);

        Assert.Null(other);
        Assert.Empty(list.Items);
        Assert.Equal(0, list.TotalCount);
    }

    [Theory]
    [InlineData("100%", "100% errors")]
    [InlineData("a_b", "a_b service")]
    [InlineData("c:\\temp", "C:\\Temp full")]
    public async Task List_ShouldTreatWildcardsAndEscapeCharacterLiterally_WhenSearching(string search, string expected)
    {
        foreach (string title in (string[])["100% errors", "1000 errors", "a_b service", "axb service", "C:\\Temp full", "c:temp"])
        {
            await this.Host.CreatedAsync(title);
        }

        PagedResult<Investigation> list = await this.ListAsync(Filter() with { Search = search });

        Assert.Equal(expected, Assert.Single(list.Items).Title);
    }

    [Fact]
    public async Task List_ShouldFilterByStatusAndCreationTimeWithOffset()
    {
        Guid first = (await this.Host.CreatedAsync("first")).Id;
        this.Host.Clock.Advance(TimeSpan.FromHours(1));
        await this.Host.CreatedAsync("second");
        await this.Host.CancelAsync(first);

        PagedResult<Investigation> cancelled = await this.ListAsync(
            Filter() with { Statuses = new HashSet<InvestigationStatus> { InvestigationStatus.Cancelled } });
        PagedResult<Investigation> later = await this.ListAsync(
            Filter() with { CreatedFrom = TestHost.Start.AddMinutes(30).ToOffset(TimeSpan.FromHours(2)) });
        PagedResult<Investigation> earlier = await this.ListAsync(
            Filter() with { CreatedTo = TestHost.Start.ToOffset(TimeSpan.FromHours(-5)) });

        Assert.Equal("first", Assert.Single(cancelled.Items).Title);
        Assert.Equal("second", Assert.Single(later.Items).Title);
        Assert.Equal("first", Assert.Single(earlier.Items).Title);
    }

    [Fact]
    public async Task List_ShouldSortTitlesIgnoringCaseAndPageResult()
    {
        foreach (string title in (string[])["beta", "Alpha", "gamma"])
        {
            await this.Host.CreatedAsync(title);
            this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        PagedResult<Investigation> byTitle = await this.ListAsync(
            Filter() with { SortBy = InvestigationSortField.Title, Descending = false, PageSize = 2 });
        PagedResult<Investigation> secondPage = await this.ListAsync(
            Filter() with { SortBy = InvestigationSortField.Title, Descending = false, PageSize = 2, Page = 2 });
        PagedResult<Investigation> newestFirst = await this.ListAsync(Filter());
        PagedResult<Investigation> beyond = await this.ListAsync(Filter() with { Page = 10000, PageSize = 100 });

        Assert.Equal(["Alpha", "beta"], byTitle.Items.Select(x => x.Title));
        Assert.Equal(["gamma"], secondPage.Items.Select(x => x.Title));
        Assert.Equal(3, secondPage.TotalCount);
        Assert.Equal(["gamma", "Alpha", "beta"], newestFirst.Items.Select(x => x.Title));
        Assert.Empty(beyond.Items);
    }

    private Task<PagedResult<Investigation>> ListAsync(InvestigationListFilter filter, Guid? workspaceId = null) =>
        this.Host.RunAsync((IInvestigationRepository repository) =>
            repository.ListAsync(workspaceId ?? TestHost.WorkspaceOne, filter, TestContext.Current.CancellationToken));

    private static InvestigationListFilter Filter() =>
        new(new HashSet<InvestigationStatus>(), null, null, null, InvestigationSortField.CreatedAt, true, 1, 20);
}
