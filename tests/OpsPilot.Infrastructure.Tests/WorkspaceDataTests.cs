using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;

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

    [Fact]
    public async Task Seeding_ShouldBeIdempotentAndMatchConfiguredMemberships()
    {
        SeedMembership[] memberships = [new(TestHost.Alice, TestHost.WorkspaceTwo, WorkspaceRole.Viewer)];

        await this.Host.SeedAsync(memberships);
        await this.Host.SeedAsync(memberships);

        Assert.Null(await this.RoleAsync(TestHost.WorkspaceOne, TestHost.Alice));
        Assert.Equal(WorkspaceRole.Viewer, await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Alice));
        Assert.Equal(WorkspaceRole.Member, await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Bob));
        Assert.Equal(2, await this.Host.QueryAsync(context => context.Users.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Equal(
            $"{TestHost.Alice}@development.invalid",
            await this.Host.QueryAsync(context => context.Users.Where(x => x.Id == TestHost.Alice)
                .Select(x => x.Email)
                .SingleAsync(TestContext.Current.CancellationToken))
        );
    }

    [Fact]
    public async Task Seeding_ShouldRemoveOldMemberships_WhenUserHasNone()
    {
        await this.Host.SeedAsync([TestHost.Alice], []);

        Assert.Null(await this.RoleAsync(TestHost.WorkspaceOne, TestHost.Alice));
        Assert.Equal(WorkspaceRole.Member, await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Bob));
    }

    [Fact]
    public async Task Seeding_ShouldReactivateConfiguredUserAndWorkspace()
    {
        await this.Host.QueryAsync(context => context.Users
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.IsActive, false), TestContext.Current.CancellationToken));
        await this.Host.QueryAsync(context => context.Workspaces
            .ExecuteUpdateAsync(x => x.SetProperty(w => w.IsActive, false), TestContext.Current.CancellationToken));

        await this.Host.SeedAsync(new SeedMembership(TestHost.Alice, TestHost.WorkspaceOne, WorkspaceRole.Member));

        Assert.Equal(WorkspaceRole.Member, await this.RoleAsync(TestHost.WorkspaceOne, TestHost.Alice));
        Assert.Null(await this.RoleAsync(TestHost.WorkspaceTwo, TestHost.Bob));
    }

    private Task<WorkspaceRole?> RoleAsync(Guid workspaceId, Guid userId) =>
        this.Host.RunAsync((IWorkspaceMembershipReader reader) =>
            reader.GetRoleAsync(workspaceId, userId, TestContext.Current.CancellationToken));
}
