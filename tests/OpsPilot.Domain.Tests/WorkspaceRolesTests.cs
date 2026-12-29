using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Domain.Tests;

public sealed class WorkspaceRolesTests
{
    [Theory]
    [InlineData(WorkspaceRole.Owner, WorkspaceRole.Owner, true)]
    [InlineData(WorkspaceRole.Owner, WorkspaceRole.Viewer, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Owner, false)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Admin, true)]
    [InlineData(WorkspaceRole.Admin, WorkspaceRole.Member, true)]
    [InlineData(WorkspaceRole.Member, WorkspaceRole.Viewer, false)]
    [InlineData(WorkspaceRole.Viewer, WorkspaceRole.Viewer, false)]
    [InlineData((WorkspaceRole)99, WorkspaceRole.Viewer, false)]
    public void CanManage_ShouldKeepOwnersToOwners(WorkspaceRole actor, WorkspaceRole role, bool expected)
    {
        Assert.Equal(expected, WorkspaceRoles.CanManage(actor, role));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("a\nb")]
    [InlineData("\ud800")]
    public void Create_ShouldReject_WhenNameCannotBeShown(string? name)
    {
        Assert.Equal(WorkspaceErrors.InvalidName, WorkspaceName.Create(name).Value);
    }

    [Fact]
    public void Create_ShouldTrimAndLimitTheName()
    {
        Assert.Equal("Platform", WorkspaceName.Create(" Platform ").Value);
        Assert.Equal(WorkspaceErrors.InvalidName, WorkspaceName.Create(new string('a', 151)).Value);
    }
}
