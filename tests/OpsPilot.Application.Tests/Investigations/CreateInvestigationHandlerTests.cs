using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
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
            .HandleAsync(Command(harness, workspaceId), CancellationToken.None);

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
            .HandleAsync(Command(harness, workspaceId, from: Now.AddHours(-3)), CancellationToken.None);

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
            .HandleAsync(Command(harness, workspaceId), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
        Assert.Empty(harness.Repository.Saved);
    }

    [Fact]
    public async Task Handle_ShouldCheckAuthorizationBeforeValidation()
    {
        var harness = new ApplicationHarness();

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(harness, Guid.NewGuid(), title: ""), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Handle_ShouldScheduleOneJobForCreatorAndSaveOnce()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);

        await harness.CreateHandler().HandleAsync(Command(harness, workspaceId), CancellationToken.None);

        (Investigation investigation, Guid initiator, JobType type, Guid? aiProviderId) = Assert.Single(harness.Scheduler.Scheduled);
        Assert.Equal(Assert.Single(harness.Repository.Saved), investigation);
        Assert.Equal(harness.CurrentUser.UserId, initiator);
        Assert.Null(aiProviderId);
        Assert.Equal(JobType.RunInvestigation, type);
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
            .HandleAsync(Command(harness, workspaceId) with { IdempotencyKey = key }, CancellationToken.None);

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
            .HandleAsync(Command(harness, workspaceId) with { IdempotencyKey = new string('k', 255) }, CancellationToken.None);
        Result<InvestigationDetails> rejected = await harness
            .CreateHandler()
            .HandleAsync(Command(harness, workspaceId) with { IdempotencyKey = new string('k', 256) }, CancellationToken.None);

        Assert.IsType<InvestigationDetails>(accepted.Value);
        Assert.Equal(IdempotencyErrors.InvalidKey, Assert.IsType<Error>(rejected.Value));
    }

    [Fact]
    public async Task Handle_ShouldReturnOriginal_WhenKeyIsRepeated()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        CreateInvestigationCommand command = Command(harness, workspaceId) with { IdempotencyKey = "key-1" };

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

    [Fact]
    public async Task Handle_ShouldKeepDistinctIntegrations()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        Guid first = harness.AddIntegration(workspaceId, "One").Id;
        Guid second = harness.AddIntegration(workspaceId, "Two").Id;

        Result<InvestigationDetails> result = await harness.CreateHandler().HandleAsync(
            Command(harness, workspaceId) with { IntegrationIds = [second, first, second] },
            CancellationToken.None
        );

        Assert.Equal(new[] { first, second }.Order(), Assert.IsType<InvestigationDetails>(result.Value).IntegrationIds);
    }

    [Fact]
    public async Task Handle_ShouldReturnSameError_WhenIntegrationIsUnknownOrOfAnotherWorkspace()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        Guid foreign = harness.AddIntegration(Guid.NewGuid()).Id;

        foreach (Guid id in new[] { foreign, Guid.NewGuid() })
        {
            Result<InvestigationDetails> result = await harness.CreateHandler().HandleAsync(
                Command(harness, workspaceId) with { IntegrationIds = [id] },
                CancellationToken.None
            );

            Assert.Equal(InvestigationErrors.UnknownIntegration, Assert.IsType<Error>(result.Value));
        }

        Assert.Empty(harness.Repository.Saved);
    }

    [Fact]
    public async Task Handle_ShouldReturnError_WhenIntegrationIsDisabled()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        Integration integration = harness.AddIntegration(workspaceId);
        integration.Disable(Now);

        Result<InvestigationDetails> result = await harness.CreateHandler().HandleAsync(
            Command(harness, workspaceId) with { IntegrationIds = [integration.Id] },
            CancellationToken.None
        );

        Assert.Equal(InvestigationErrors.IntegrationDisabled, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Handle_ShouldReturnOriginal_WhenIntegrationWasDisabledAfterTheFirstRequest()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        Integration integration = harness.AddIntegration(workspaceId);
        CreateInvestigationCommand command =
            Command(harness, workspaceId) with { IntegrationIds = [integration.Id], IdempotencyKey = "key-1" };

        await harness.CreateHandler().HandleAsync(command, CancellationToken.None);
        integration.Disable(Now);
        Result<InvestigationDetails> repeated = await harness.CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.Equal(Assert.Single(harness.Repository.Saved).Id, Assert.IsType<InvestigationDetails>(repeated.Value).Id);
    }

    [Fact]
    public async Task Handle_ShouldReturnConflict_WhenKeyIsRepeatedWithOtherIntegrations()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Member);
        Guid first = harness.AddIntegration(workspaceId, "One").Id;
        Guid second = harness.AddIntegration(workspaceId, "Two").Id;
        CreateInvestigationCommand command =
            Command(harness, workspaceId) with { IntegrationIds = [first], IdempotencyKey = "key-1" };

        await harness.CreateHandler().HandleAsync(command, CancellationToken.None);
        Result<InvestigationDetails> repeated = await harness
            .CreateHandler()
            .HandleAsync(command with { IntegrationIds = [second] }, CancellationToken.None);

        Assert.Equal(ErrorType.Conflict, Assert.IsType<Error>(repeated.Value).Type);
    }

    private static CreateInvestigationCommand Command(
        ApplicationHarness harness,
        Guid workspaceId,
        string title = "High API latency",
        DateTimeOffset? from = null
    ) =>
        new(
            workspaceId,
            title,
            null,
            from ?? Now.AddHours(-1),
            Now,
            [(harness.Integrations.Saved.Find(x => x.WorkspaceId == workspaceId) ?? harness.AddIntegration(workspaceId)).Id]
        );
}
