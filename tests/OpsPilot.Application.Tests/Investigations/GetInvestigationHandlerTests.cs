using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.GetInvestigation;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Investigations;

public sealed class GetInvestigationHandlerTests
{
    private static readonly DateTimeOffset Now = ApplicationHarness.Now;

    [Fact]
    public async Task Returns_the_investigation_from_an_accessible_workspace()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(WorkspaceRole.Viewer);
        Investigation investigation = Seed(harness, workspaceId);

        Result<InvestigationDetails> result = await harness
            .GetHandler()
            .HandleAsync(new GetInvestigationQuery(workspaceId, investigation.Id), CancellationToken.None);

        Assert.Equal(investigation.Id, Assert.IsType<InvestigationDetails>(result.Value).Id);
    }

    [Fact]
    public async Task Investigation_from_another_workspace_is_not_found_even_for_a_member()
    {
        var harness = new ApplicationHarness();
        Guid memberWorkspace = harness.JoinWorkspace(WorkspaceRole.Owner);
        Investigation foreign = Seed(harness, Guid.NewGuid());

        Result<InvestigationDetails> result = await harness
            .GetHandler()
            .HandleAsync(new GetInvestigationQuery(memberWorkspace, foreign.Id), CancellationToken.None);

        Assert.Equal(InvestigationErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Non_member_gets_workspace_not_found()
    {
        var harness = new ApplicationHarness();
        var workspaceId = Guid.NewGuid();
        Investigation investigation = Seed(harness, workspaceId);

        Result<InvestigationDetails> result = await harness
            .GetHandler()
            .HandleAsync(new GetInvestigationQuery(workspaceId, investigation.Id), CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    private static Investigation Seed(ApplicationHarness harness, Guid workspaceId)
    {
        Investigation investigation = Assert.IsType<Investigation>(
            Investigation.Create(workspaceId, Guid.NewGuid(), "Seeded", null, Now.AddHours(-1), Now, TimeSpan.FromHours(24), Now).Value
        );
        harness.Repository.Saved.Add(investigation);
        return investigation;
    }
}
