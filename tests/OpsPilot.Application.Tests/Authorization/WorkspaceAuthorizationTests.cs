using OpsPilot.Application.Authorization;
using OpsPilot.Application.Tests.Fakes;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Tests.Authorization;

public sealed class WorkspaceAuthorizationTests
{
    [Theory]
    [InlineData(WorkspacePermission.ViewInvestigations)]
    [InlineData(WorkspacePermission.CreateInvestigations)]
    public async Task Non_member_gets_workspace_not_found(WorkspacePermission permission)
    {
        var harness = new ApplicationHarness();

        Result result = await harness.Authorization().AuthorizeAsync(Guid.NewGuid(), permission, CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Theory]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.CreateInvestigations, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.CreateInvestigations, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.CreateInvestigations, true)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.CreateInvestigations, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ViewInvestigations, true)]
    public async Task Member_permissions_follow_the_role_matrix(
        WorkspaceRole role,
        WorkspacePermission permission,
        bool granted
    )
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace(role);

        Result result = await harness.Authorization().AuthorizeAsync(workspaceId, permission, CancellationToken.None);

        if (granted)
        {
            Assert.IsType<Success>(result.Value);
        }
        else
        {
            Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
        }
    }

    [Fact]
    public async Task Membership_of_another_user_does_not_grant_access()
    {
        var harness = new ApplicationHarness();
        var workspaceId = Guid.NewGuid();
        harness.Memberships.Add(workspaceId, Guid.NewGuid(), WorkspaceRole.Owner);

        Result result = await harness
            .Authorization()
            .AuthorizeAsync(workspaceId, WorkspacePermission.ViewInvestigations, CancellationToken.None);

        Assert.Equal(WorkspaceErrors.NotFound, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Undefined_role_cannot_create_investigations()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace((WorkspaceRole)99);

        Result result = await harness
            .Authorization()
            .AuthorizeAsync(workspaceId, WorkspacePermission.CreateInvestigations, CancellationToken.None);

        Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
    }
}
