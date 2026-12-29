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
    public async Task Authorize_ShouldReturnWorkspaceNotFound_WhenUserIsNotMember(WorkspacePermission permission)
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
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.CancelInvestigations, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.CancelInvestigations, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.CancelInvestigations, true)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.CancelInvestigations, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.CancelAnyInvestigation, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.CancelAnyInvestigation, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.CancelAnyInvestigation, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.CancelAnyInvestigation, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.EditRcaDocuments, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.EditRcaDocuments, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.EditRcaDocuments, true)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.EditRcaDocuments, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.EditAnyRcaDocument, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.EditAnyRcaDocument, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.EditAnyRcaDocument, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.EditAnyRcaDocument, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ApproveRcaDocuments, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ApproveRcaDocuments, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ApproveRcaDocuments, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ApproveRcaDocuments, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ViewInvestigations, true)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ManageWorkspace, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ManageWorkspace, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ManageWorkspace, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ManageWorkspace, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ManageMembers, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ManageMembers, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ManageMembers, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ManageMembers, false)]
    [InlineData(WorkspaceRole.Owner, WorkspacePermission.ViewAuditEvents, true)]
    [InlineData(WorkspaceRole.Admin, WorkspacePermission.ViewAuditEvents, true)]
    [InlineData(WorkspaceRole.Member, WorkspacePermission.ViewAuditEvents, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ViewAuditEvents, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspacePermission.ViewWorkspace, true)]
    public async Task Authorize_ShouldFollowRoleMatrix_WhenUserIsMember(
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
    public async Task Authorize_ShouldNotGrantAccess_WhenMembershipBelongsToAnotherUser()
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
    public async Task Authorize_ShouldDenyCreation_WhenRoleIsUndefined()
    {
        var harness = new ApplicationHarness();
        Guid workspaceId = harness.JoinWorkspace((WorkspaceRole)99);

        Result result = await harness
            .Authorization()
            .AuthorizeAsync(workspaceId, WorkspacePermission.CreateInvestigations, CancellationToken.None);

        Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
    }
}
