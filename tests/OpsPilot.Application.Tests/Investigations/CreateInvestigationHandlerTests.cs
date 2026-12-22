using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Investigations;

public sealed class CreateInvestigationHandlerTests
{
    private static readonly DateTimeOffset Now = ApplicationHarness.Now;

    [Fact]
    public async Task Handle_ShouldCreateQueuedInvestigationOwnedByCurrentUser()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId), CancellationToken.None);

        InvestigationDetails details = Assert.IsType<InvestigationDetails>(result.Value);
        Investigation saved = Assert.Single(harness.Repository.Saved);
        Assert.Equal(saved.Id, details.Id);
        Assert.Equal(workspaceId, saved.WorkspaceId);
        Assert.Equal(harness.CurrentUser.UserId, saved.CreatedByUserId);
        Assert.Equal(InvestigationStatus.Queued, details.Status);
        Assert.Equal(Now, details.CreatedAt);
    }

    [Fact]
    public async Task Handle_ShouldUseConfiguredMaximumTimeRange()
    {
        var harness = new ApplicationHarness { Options = new InvestigationOptions { MaximumTimeRangeHours = 2 } };
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId, from: Now.AddHours(-3)), CancellationToken.None);

        ValidationError error = Assert.IsType<ValidationError>(result.Value);
        Assert.Equal("Investigations.TimeRangeTooLong", Assert.Single(error.Errors).Code);
        Assert.Empty(harness.Repository.Saved);
    }

    [Fact]
    public async Task Handle_ShouldReturnErrorAndSaveNothing_WhenUserIsViewer()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
        Assert.Empty(harness.Repository.Saved);
    }

    [Fact]
    public async Task Handle_ShouldCheckAuthorizationBeforeValidation()
    {
        var harness = new ApplicationHarness();

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(Guid.NewGuid(), title: ""), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Handle_ShouldScheduleOneJobForCreatorAndSaveOnce()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        await harness.CreateHandler().HandleAsync(Command(workspaceId), CancellationToken.None);

        (Investigation investigation, Guid initiator) = Assert.Single(harness.Scheduler.Scheduled);
        Assert.Equal(Assert.Single(harness.Repository.Saved), investigation);
        Assert.Equal(harness.CurrentUser.UserId, initiator);
        Assert.Equal(1, harness.UnitOfWork.Saves);
        Assert.Empty(harness.Idempotency.Entries);
    }

    [Theory]
    [InlineData("")]
    [InlineData("line\nbreak")]
    [InlineData("ключ")]
    public async Task Handle_ShouldReturnError_WhenKeyIsNotPrintableAscii(string key)
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId) with { IdempotencyKey = key }, CancellationToken.None);

        Assert.Equal(IdempotencyErrors.InvalidKey, Assert.IsType<Error>(result.Value));
        Assert.Empty(harness.Repository.Saved);
    }

    [Fact]
    public async Task Handle_ShouldAcceptKeyOf255CharactersAndReject256()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        Result<InvestigationDetails> accepted = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId) with { IdempotencyKey = new string('k', 255) }, CancellationToken.None);
        Result<InvestigationDetails> rejected = await harness
            .CreateHandler()
            .HandleAsync(Command(workspaceId) with { IdempotencyKey = new string('k', 256) }, CancellationToken.None);

        Assert.IsType<InvestigationDetails>(accepted.Value);
        Assert.Equal(IdempotencyErrors.InvalidKey, Assert.IsType<Error>(rejected.Value));
    }

    [Fact]
    public async Task Handle_ShouldReturnOriginal_WhenKeyIsRepeated()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        CreateInvestigationCommand command = Command(workspaceId) with { IdempotencyKey = "key-1" };

        Result<InvestigationDetails> first = await harness.CreateHandler().HandleAsync(command, CancellationToken.None);
        Result<InvestigationDetails> second = await harness
            .CreateHandler()
            .HandleAsync(command with { Title = "  High API latency " }, CancellationToken.None);

        Assert.Equal(
            Assert.IsType<InvestigationDetails>(first.Value).Id,
            Assert.IsType<InvestigationDetails>(second.Value).Id
        );
        Assert.Single(harness.Repository.Saved);
        Assert.Equal(Now.AddHours(24), Assert.Single(harness.Idempotency.Entries).Value.ExpiresAt);
    }

    private static CreateInvestigationCommand Command(Guid workspaceId, string title = "High API latency", DateTimeOffset? from = null) =>
        new(workspaceId, title, null, from ?? Now.AddHours(-1), Now);
}
