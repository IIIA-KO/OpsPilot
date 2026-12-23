using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Tests;

public sealed class WorkspaceDataTests : DatabaseTest
{
    [Fact]
    public async Task MembershipReader_ShouldReturnRoleOnlyForActiveUsersAndWorkspaces()
    {
        Assert.Equal(WorkspaceRole.Member, await this.RoleAsync(TestHost.WorkspaceOne, TestHost.Alice));
        Assert.Null(await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Alice));

        await this.Host.QueryAsync(context => context.Users.Where(x => x.Id == TestHost.Alice)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.IsActive, false), TestContext.Current.CancellationToken));
        await this.Host.QueryAsync(context => context.Workspaces.Where(x => x.Id == TestHost.WorkspaceTwo)
            .ExecuteUpdateAsync(x => x.SetProperty(w => w.IsActive, false), TestContext.Current.CancellationToken));

        Assert.Null(await this.RoleAsync(TestHost.WorkspaceOne, TestHost.Alice));
        Assert.Null(await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Bob));
    }

    private Task<WorkspaceRole?> RoleAsync(Guid workspaceId, Guid userId) =>
        this.Host.RunAsync((IWorkspaceMembershipReader reader) =>
            reader.GetRoleAsync(workspaceId, userId, TestContext.Current.CancellationToken));
}
