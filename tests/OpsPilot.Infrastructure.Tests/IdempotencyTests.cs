using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Tests;

public sealed class IdempotencyTests : DatabaseTest
{
    [Fact]
    public async Task Create_ShouldStoreOneInvestigationAndOneJob_WhenSameKeyIsUsedConcurrently()
    {
        Result<InvestigationDetails> inner = default;
        this.Host.Saves.BeforeNextSave(async () => inner = await this.Host.CreateAsync(key: "key"));

        Result<InvestigationDetails> outer = await this.Host.CreateAsync(key: "key");

        Assert.Equal(Id(inner), Id(outer));
        await this.AssertCountsAsync(investigations: 1, jobs: 1);
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenKeyIsReusedWithAnotherBody()
    {
        await this.Host.CreateAsync(key: "key");

        Result<InvestigationDetails> result = await this.Host.CreateAsync("Another title", key: "key");

        Assert.Equal(IdempotencyErrors.KeyReused, Assert.IsType<Error>(result.Value));
        await this.AssertCountsAsync(investigations: 1, jobs: 1);
    }

    [Fact]
    public async Task Create_ShouldScopeKeysToWorkspaceAndUser()
    {
        Guid first = Id(await this.Host.CreateAsync(key: "key"));
        this.Host.CurrentUser.UserId = TestHost.Bob;

        Guid second = Id(await this.Host.CreateAsync(key: "key", workspaceId: TestHost.WorkspaceTwo));

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Create_ShouldNotReplayKey_WhenAccessIsLost()
    {
        await this.Host.CreateAsync(key: "key");
        await this.Host.SeedAsync([TestHost.Alice], []);

        Result<InvestigationDetails> result = await this.Host.CreateAsync(key: "key");

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Create_ShouldAcceptKeyAgain_WhenKeyIsExpired()
    {
        Guid first = Id(await this.Host.CreateAsync(key: "key"));
        this.Host.Clock.Advance(TimeSpan.FromHours(24));

        Guid second = Id(await this.Host.CreateAsync("Another title", key: "key"));

        Assert.NotEqual(first, second);
        await this.AssertCountsAsync(investigations: 2, jobs: 2);
    }

    [Fact]
    public async Task Create_ShouldStoreOneInvestigation_WhenExpiredKeyIsReusedConcurrently()
    {
        await this.Host.CreateAsync(key: "key");
        this.Host.Clock.Advance(TimeSpan.FromHours(25));
        Result<InvestigationDetails> inner = default;
        this.Host.Saves.BeforeNextSave(async () => inner = await this.Host.CreateAsync(key: "key"));

        Result<InvestigationDetails> outer = await this.Host.CreateAsync(key: "key");

        Assert.Equal(Id(inner), Id(outer));
        await this.AssertCountsAsync(investigations: 2, jobs: 2);
    }

    [Fact]
    public async Task Cleanup_ShouldRemoveOnlyExpiredRecords()
    {
        await this.Host.CreateAsync(key: "old");
        this.Host.Clock.Advance(TimeSpan.FromHours(23));
        await this.Host.CreateAsync(key: "new");
        this.Host.Clock.Advance(TimeSpan.FromHours(1));

        int removed = await this.Host.RunAsync((IIdempotencyStore store) =>
            store.RemoveExpiredAsync(this.Host.Clock.GetUtcNow(), TestContext.Current.CancellationToken));

        Assert.Equal(1, removed);
        Assert.Equal("new", await this.Host.QueryAsync(context => context.IdempotencyRecords
            .Select(x => x.IdempotencyKey)
            .SingleAsync(TestContext.Current.CancellationToken)));
    }

    private static Guid Id(Result<InvestigationDetails> result) => Assert.IsType<InvestigationDetails>(result.Value).Id;

    private async Task AssertCountsAsync(int investigations, int jobs)
    {
        Assert.Equal(investigations, await this.Host.QueryAsync(context =>
            context.Investigations.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(jobs, (await this.Host.JobsAsync()).Length);
    }
}
