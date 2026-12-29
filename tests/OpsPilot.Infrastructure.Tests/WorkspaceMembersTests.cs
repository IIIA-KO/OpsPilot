using Microsoft.EntityFrameworkCore;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class WorkspaceMembersTests : AccountTest
{
    private static readonly Guid Olga = Guid.Parse("0193f0a0-0000-7000-8000-000000000201");
    private static readonly Guid Oscar = Guid.Parse("0193f0a0-0000-7000-8000-000000000202");
    private static readonly Guid Adam = Guid.Parse("0193f0a0-0000-7000-8000-000000000203");
    private static readonly Guid Mia = Guid.Parse("0193f0a0-0000-7000-8000-000000000204");
    private static readonly Guid Workspace = Guid.Parse("0193f0a0-0000-7000-8000-0000000002a1");

    [Fact]
    public async Task ChangeRole_ShouldChangeTheRoleAndNameTheActorInTheAudit()
    {
        await this.TeamAsync();

        Result<WorkspaceMember> changed = await this.ChangeAsync(Adam, Mia, WorkspaceRole.Viewer);

        Assert.Equal(WorkspaceRole.Viewer, Assert.IsType<WorkspaceMember>(changed.Value).Role);
        Assert.Equal(WorkspaceRole.Viewer, await this.RoleAsync(Mia));
        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal(
            ("WorkspaceMembership.RoleChanged", (Guid?)Workspace, (Guid?)Adam, AuditActorType.User),
            (audit.Action, audit.WorkspaceId, audit.ActorUserId, audit.ActorType)
        );
        Assert.Contains($"\"userId\": \"{Mia}\"", audit.Metadata);
    }

    [Fact]
    public async Task Admin_ShouldNotTouchOrMakeAnOwner()
    {
        await this.TeamAsync();

        Assert.Equal(WorkspaceErrors.OwnerRequired, (await this.ChangeAsync(Adam, Olga, WorkspaceRole.Member)).Value);
        Assert.Equal(WorkspaceErrors.OwnerRequired, (await this.ChangeAsync(Adam, Mia, WorkspaceRole.Owner)).Value);
        Assert.Equal(WorkspaceErrors.OwnerRequired, (await this.ChangeAsync(Adam, Adam, WorkspaceRole.Owner)).Value);
        Assert.Equal(WorkspaceErrors.OwnerRequired, (await this.RemoveAsync(Adam, Olga)).Value);
        Assert.Empty(await this.AuditAsync());
        Assert.Equal(WorkspaceRole.Owner, await this.RoleAsync(Olga));
    }

    [Fact]
    public async Task Change_ShouldRefuseThoseWhoDoNotManageMembers()
    {
        await this.TeamAsync();

        Assert.Equal(WorkspaceErrors.AccessDenied, (await this.ChangeAsync(Mia, Mia, WorkspaceRole.Admin)).Value);
        Assert.Equal(WorkspaceErrors.AccessDenied, (await this.RemoveAsync(Mia, Adam)).Value);
        Assert.Equal(WorkspaceErrors.NotFound, (await this.RemoveAsync(TestHost.Bob, Mia)).Value);
        Assert.Equal(WorkspaceErrors.MemberNotFound, (await this.RemoveAsync(Olga, TestHost.Bob)).Value);
    }

    [Fact]
    public async Task Change_ShouldKeepTheLastOwner()
    {
        await this.TeamAsync();
        Assert.IsType<Success>((await this.RemoveAsync(Olga, Oscar)).Value);

        Assert.Equal(AccountErrors.LastOwner, (await this.ChangeAsync(Olga, Olga, WorkspaceRole.Admin)).Value);
        Assert.Equal(AccountErrors.LastOwner, (await this.RemoveAsync(Olga, Olga)).Value);
    }

    [Fact]
    public async Task Change_ShouldLeaveOneOwner_WhenTwoOwnersDemoteEachOtherAtOnce()
    {
        await this.TeamAsync();
        Task<Result<WorkspaceMember>>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = this.ChangeAsync(Oscar, Olga, WorkspaceRole.Member);
            await this.WaitUntilBlockedAsync(other);
        });

        Result<WorkspaceMember> first = await this.ChangeAsync(Olga, Oscar, WorkspaceRole.Member);

        Assert.IsType<WorkspaceMember>(first.Value);
        Assert.Equal(WorkspaceErrors.AccessDenied, (await other!).Value);
        Assert.Equal(WorkspaceRole.Owner, await this.RoleAsync(Olga));
    }

    [Fact]
    public async Task List_ShouldShowOnlyThisWorkspace()
    {
        await this.TeamAsync();

        PagedResult<WorkspaceMember> first = await this.Host.RunAsync((IWorkspaceMembers members) =>
            members.ListAsync(Workspace, new PageRequest(1, 3), Token));
        PagedResult<WorkspaceMember> second = await this.Host.RunAsync((IWorkspaceMembers members) =>
            members.ListAsync(Workspace, new PageRequest(2, 3), Token));

        Assert.Equal(4, first.TotalCount);
        Assert.Equal(
            [Olga, Oscar, Adam, Mia],
            first.Items.Concat(second.Items).Select(x => x.UserId)
        );
    }

    private Task TeamAsync() =>
        this.Host.SeedAsync(
            new SeedMembership(Olga, Workspace, WorkspaceRole.Owner),
            new SeedMembership(Oscar, Workspace, WorkspaceRole.Owner),
            new SeedMembership(Adam, Workspace, WorkspaceRole.Admin),
            new SeedMembership(Mia, Workspace, WorkspaceRole.Member)
        );

    private Task<Result<WorkspaceMember>> ChangeAsync(Guid actor, Guid user, WorkspaceRole role) =>
        this.Host.RunAsync((IWorkspaceMembers members) => members.ChangeRoleAsync(Workspace, actor, user, role, Token));

    private Task<Result> RemoveAsync(Guid actor, Guid user) =>
        this.Host.RunAsync((IWorkspaceMembers members) => members.RemoveAsync(Workspace, actor, user, Token));

    private Task<WorkspaceRole?> RoleAsync(Guid user) =>
        this.Host.QueryAsync(context => context.Memberships
            .Where(x => x.WorkspaceId == Workspace && x.UserId == user)
            .Select(x => (WorkspaceRole?)x.Role)
            .SingleOrDefaultAsync(Token));
}
