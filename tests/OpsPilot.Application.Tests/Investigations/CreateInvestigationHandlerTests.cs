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
    public async Task Creates_a_queued_investigation_owned_by_the_current_user()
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
    public async Task Uses_the_configured_maximum_time_range()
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
    public async Task Viewer_cannot_create_and_nothing_is_saved()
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
    public async Task Authorization_is_checked_before_validation()
    {
        var harness = new ApplicationHarness();

        Result<InvestigationDetails> result = await harness
            .CreateHandler()
            .HandleAsync(Command(Guid.NewGuid(), title: ""), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    private static CreateInvestigationCommand Command(Guid workspaceId, string title = "High API latency", DateTimeOffset? from = null) =>
        new(workspaceId, title, null, from ?? Now.AddHours(-1), Now);
}
