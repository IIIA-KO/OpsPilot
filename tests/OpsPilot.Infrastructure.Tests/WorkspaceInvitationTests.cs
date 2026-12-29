using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class WorkspaceInvitationTests : AccountTest
{
    private static readonly Guid Olga = Guid.Parse("0193f0a0-0000-7000-8000-000000000201");
    private static readonly Guid Adam = Guid.Parse("0193f0a0-0000-7000-8000-000000000203");
    private static readonly Guid Mia = Guid.Parse("0193f0a0-0000-7000-8000-000000000204");
    private static readonly Guid Workspace = Guid.Parse("0193f0a0-0000-7000-8000-0000000002a1");

    [Fact]
    public async Task Register_ShouldCreateTheInvitedAccountOnce()
    {
        await this.TeamAsync();
        string code = await this.InviteAsync(Adam);

        ProvisionedAccount account = Assert.IsType<ProvisionedAccount>((await this.RegisterAsync(code)).Value);

        Assert.Equal(Email, (await this.UserAsync(account.UserId)).Email);
        Assert.Equal(WorkspaceRole.Member, await this.RoleAsync(account.UserId));
        Assert.Empty(await this.RowsAsync("workspace_invitations"));
        AuditEventRecord joined = Assert.Single(await this.AuditAsync(), x => x.Action == "WorkspaceMembership.Created");
        Assert.Equal((account.UserId, Workspace), (joined.ActorUserId, joined.WorkspaceId));
        Assert.Contains($"\"invitedBy\": \"{Adam}\"", joined.Metadata);
        Assert.Equal(InvitationErrors.Invalid, (await this.RegisterAsync(code)).Value);
    }

    [Fact]
    public async Task Create_ShouldStoreOnlyAHashAndReplaceTheOldInvitation()
    {
        await this.TeamAsync();
        string old = await this.InviteAsync(Adam);
        string code = await this.InviteAsync(Olga, Email.ToUpperInvariant());

        Assert.Single(await this.RowsAsync("workspace_invitations"));
        Assert.Single(await this.AuditAsync(), x => x.Metadata!.Contains("replaced", StringComparison.Ordinal));
        Assert.All(
            [.. await this.RowsAsync("workspace_invitations"), .. await this.RowsAsync("audit_events")],
            row => Assert.DoesNotContain(code, row)
        );
        Assert.Equal(InvitationErrors.Invalid, (await this.PreviewAsync(old)).Value);
        Assert.Equal("Test workspace", Assert.IsType<InvitationPreview>((await this.PreviewAsync(code)).Value).WorkspaceName);
    }

    [Fact]
    public async Task Create_ShouldRefuseOwnersMembersAndBadAddresses()
    {
        await this.TeamAsync();

        Assert.Equal(InvitationErrors.OwnerRole, (await this.CreateAsync(Olga, Email, WorkspaceRole.Owner)).Value);
        Assert.Equal(InvitationErrors.InvalidEmail, (await this.CreateAsync(Olga, "nobody")).Value);
        Assert.Equal(
            WorkspaceErrors.AlreadyMember,
            (await this.CreateAsync(Olga, TestAccounts.Email(Mia).ToUpperInvariant())).Value
        );
        Assert.Equal(WorkspaceErrors.AccessDenied, (await this.CreateAsync(Mia, Email)).Value);
        Assert.Equal(WorkspaceErrors.NotFound, (await this.CreateAsync(TestHost.Bob, Email)).Value);
        Assert.Empty(await this.AuditAsync());
    }

    [Fact]
    public async Task Create_ShouldStopAtTheLimit()
    {
        await this.TeamAsync();
        await this.Host.QueryAsync(context =>
        {
            context.Invitations.AddRange(Enumerable.Range(0, WorkspaceLimits.MaximumOpenInvitations).Select(x => new InvitationRecord
            {
                Id = Guid.CreateVersion7(),
                WorkspaceId = Workspace,
                Email = $"{x}@example.test",
                NormalizedEmail = $"{x}@EXAMPLE.TEST",
                Role = WorkspaceRole.Viewer,
                CodeHash = BitConverter.GetBytes(x),
                InvitedByUserId = Olga,
                CreatedAt = TestHost.Start,
                ExpiresAt = TestHost.Start.AddDays(1),
            }));

            return context.SaveChangesAsync(Token);
        });

        Assert.Equal(InvitationErrors.TooMany, (await this.CreateAsync(Olga, Email)).Value);
        Assert.IsType<IssuedInvitation>((await this.CreateAsync(Olga, "5@example.test")).Value);
        this.Host.Clock.Advance(TimeSpan.FromDays(1));
        Assert.IsType<IssuedInvitation>((await this.CreateAsync(Olga, Email)).Value);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("inviter demoted")]
    [InlineData("inviter removed")]
    [InlineData("inviter disabled")]
    [InlineData("workspace closed")]
    public async Task Invitation_ShouldStopWorking(string reason)
    {
        await this.TeamAsync();
        Guid existing = await this.AccountAsync();
        string code = await this.InviteAsync(Adam);
        switch (reason)
        {
            case "expired":
                this.Host.Clock.Advance(TimeSpan.FromDays(7));
                break;
            case "revoked":
                Assert.IsType<Success>((await this.RevokeAsync(await this.InvitationIdAsync())).Value);
                break;
            case "inviter demoted":
                await this.Host.RunAsync((IWorkspaceMembers members) =>
                    members.ChangeRoleAsync(Workspace, Olga, Adam, WorkspaceRole.Member, Token));
                break;
            case "inviter removed":
                await this.Host.RunAsync((IWorkspaceMembers members) => members.RemoveAsync(Workspace, Olga, Adam, Token));
                break;
            case "inviter disabled":
                await this.Host.RunAsync((IAccountProvisioning provisioning) =>
                    provisioning.DisableAsync(TestAccounts.Email(Adam), false, Token));
                break;
            default:
                await this.Host.QueryAsync(context => context.Workspaces.Where(x => x.Id == Workspace)
                    .ExecuteUpdateAsync(x => x.SetProperty(y => y.IsActive, false), Token));
                break;
        }

        Assert.Equal(InvitationErrors.Invalid, (await this.PreviewAsync(code)).Value);
        Assert.Equal(InvitationErrors.Invalid, (await this.RegisterAsync(code)).Value);
        Assert.Equal(InvitationErrors.Invalid, (await this.AcceptAsync(code, existing)).Value);
        Assert.Null(await this.RoleAsync(existing));
        Assert.Empty(await this.Host.RunAsync((IWorkspaceInvitations invitations) => invitations.ListAsync(Workspace, Token)));
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("demoted")]
    [InlineData("removed")]
    [InlineData("password reset")]
    public async Task Invitation_ShouldStayInvalid_WhenTheInviterMayInviteAgain(string reason)
    {
        await this.TeamAsync();
        string code = await this.InviteAsync(Adam);
        string adam = TestAccounts.Email(Adam);
        switch (reason)
        {
            case "disabled":
                await this.Host.RunAsync((IAccountProvisioning accounts) => accounts.DisableAsync(adam, false, Token));
                await this.Host.RunAsync((IAccountProvisioning accounts) => accounts.EnableAsync(adam, Token));
                break;
            case "demoted":
                await this.ChangeRoleAsync(Adam, WorkspaceRole.Viewer);
                await this.ChangeRoleAsync(Adam, WorkspaceRole.Admin);
                break;
            case "removed":
                await this.RemoveAsync(Adam);
                await this.Host.SeedAsync(new SeedMembership(Adam, Workspace, WorkspaceRole.Admin));
                break;
            default:
                await this.Host.RunAsync((IAccountProvisioning accounts) =>
                    accounts.ResetPasswordAsync(adam, Password, Token));
                break;
        }

        Assert.IsType<IssuedInvitation>((await this.CreateAsync(Adam, "other@example.test")).Value);
        Assert.Equal(InvitationErrors.Invalid, (await this.PreviewAsync(code)).Value);
    }

    [Fact]
    public async Task Create_ShouldFail_WhenThePasswordIsResetWhileItWaits()
    {
        await this.TeamAsync();
        Guid session = await this.SessionAsync(Adam);
        Task<Result<IssuedInvitation>>? waiting = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            waiting = Task.Run(() => this.CreateAsync(Adam, session, Email, WorkspaceRole.Admin), Token);
            await Task.Delay(300, Token);
            Assert.False(waiting.IsCompleted);
        });

        await this.Host.RunAsync((IAccountProvisioning accounts) =>
            accounts.ResetPasswordAsync(TestAccounts.Email(Adam), Password, Token));

        Assert.Equal(AccountErrors.InvalidCredentials, (await waiting!).Value);
        Assert.Empty(await this.RowsAsync("workspace_invitations"));
    }

    [Fact]
    public async Task Accept_ShouldFail_WhenThePersonWasAddedAndRemovedMeanwhile()
    {
        await this.TeamAsync();
        Guid invited = await this.AccountAsync();
        string code = await this.InviteAsync(Adam, role: WorkspaceRole.Admin);
        await this.Host.SeedAsync(new SeedMembership(invited, Workspace, WorkspaceRole.Viewer));
        await this.RemoveAsync(invited);

        Assert.Equal(InvitationErrors.Invalid, (await this.AcceptAsync(code, invited)).Value);
    }

    [Fact]
    public async Task Accept_ShouldJoinOnlyTheInvitedAccount()
    {
        await this.TeamAsync();
        Guid invited = await this.AccountAsync();
        string code = await this.InviteAsync(Adam, Email.ToLowerInvariant(), WorkspaceRole.Admin);

        Assert.Equal(InvitationErrors.OtherAccount, (await this.AcceptAsync(code, TestHost.Bob)).Value);
        Assert.Equal(AccountErrors.EmailTaken, (await this.RegisterAsync(code)).Value);
        Assert.IsType<ProvisionedAccount>((await this.AcceptAsync(code, invited)).Value);

        Assert.Equal(WorkspaceRole.Admin, await this.RoleAsync(invited));
        Assert.Null(await this.RoleAsync(TestHost.Bob));
    }

    [Fact]
    public async Task Accept_ShouldJoinOnce_WhenUsedTwiceAtOnce()
    {
        await this.TeamAsync();
        Guid invited = await this.AccountAsync();
        string code = await this.InviteAsync(Adam);
        Task<Result<ProvisionedAccount>>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = this.AcceptAsync(code, invited);
            await this.WaitUntilBlockedAsync(other);
        });

        Assert.IsType<ProvisionedAccount>((await this.AcceptAsync(code, invited)).Value);

        Assert.Equal(InvitationErrors.Invalid, (await other!).Value);
        Assert.Single(await this.AuditAsync(), x => x.Action == "WorkspaceMembership.Created");
    }

    [Fact]
    public async Task Accept_ShouldFail_WhenTheInviterIsRemovedAtOnce()
    {
        await this.TeamAsync();
        Guid invited = await this.AccountAsync();
        string code = await this.InviteAsync(Adam);
        Task<Result<ProvisionedAccount>>? accepting = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            accepting = this.AcceptAsync(code, invited);
            await this.WaitUntilBlockedAsync(accepting);
        });

        await this.Host.RunAsync((IWorkspaceMembers members) => members.RemoveAsync(Workspace, Olga, Adam, Token));

        Assert.Equal(InvitationErrors.Invalid, (await accepting!).Value);
        Assert.Null(await this.RoleAsync(invited));
    }

    [Fact]
    public async Task Register_ShouldKeepTheInvitation_WhenThePasswordIsNotAccepted()
    {
        await this.TeamAsync();
        string code = await this.InviteAsync(Adam);

        Assert.IsAssignableFrom<Error>((await this.RegisterAsync(code, "short")).Value);

        Assert.IsType<ProvisionedAccount>((await this.RegisterAsync(code)).Value);
    }

    [Fact]
    public async Task Revoke_ShouldNotReachAnotherWorkspace()
    {
        await this.TeamAsync();
        await this.InviteAsync(Adam);
        Guid id = await this.InvitationIdAsync();
        await this.Host.SeedAsync(new SeedMembership(TestHost.Bob, TestHost.WorkspaceTwo, WorkspaceRole.Owner));

        Result other = await this.Host.RunAsync((IWorkspaceInvitations invitations) =>
            invitations.RevokeAsync(TestHost.WorkspaceTwo, TestHost.Bob, id, Token));

        Assert.Equal(InvitationErrors.NotFound, other.Value);
        Assert.Single(await this.RowsAsync("workspace_invitations"));
    }

    [Fact]
    public async Task RemoveExpired_ShouldKeepOpenInvitations()
    {
        await this.TeamAsync();
        await this.InviteAsync(Adam);
        this.Host.Clock.Advance(TimeSpan.FromDays(6));
        await this.InviteAsync(Adam, "later@example.test");
        this.Host.Clock.Advance(TimeSpan.FromDays(1));

        int removed = await this.Host.RunAsync((IWorkspaceInvitations invitations) => invitations.RemoveExpiredAsync(Token));

        Assert.Equal(1, removed);
        Assert.Contains("later@example.test", Assert.Single(await this.RowsAsync("workspace_invitations")));
    }

    private Task TeamAsync() =>
        this.Host.SeedAsync(
            new SeedMembership(Olga, Workspace, WorkspaceRole.Owner),
            new SeedMembership(Adam, Workspace, WorkspaceRole.Admin),
            new SeedMembership(Mia, Workspace, WorkspaceRole.Member)
        );

    private Task<Result<WorkspaceMember>> ChangeRoleAsync(Guid user, WorkspaceRole role) =>
        this.Host.RunAsync((IWorkspaceMembers members) =>
            members.ChangeRoleAsync(Workspace, Olga, user, role, Token));

    private Task<Result> RemoveAsync(Guid user) =>
        this.Host.RunAsync((IWorkspaceMembers members) => members.RemoveAsync(Workspace, Olga, user, Token));

    private async Task<string> InviteAsync(Guid actor, string email = Email, WorkspaceRole role = WorkspaceRole.Member) =>
        Assert.IsType<IssuedInvitation>((await this.CreateAsync(actor, email, role)).Value).Code;

    private async Task<Result<IssuedInvitation>> CreateAsync(
        Guid actor,
        string email,
        WorkspaceRole role = WorkspaceRole.Member
    ) =>
        await this.CreateAsync(actor, await this.SessionAsync(actor), email, role);

    private Task<Result<IssuedInvitation>> CreateAsync(Guid actor, Guid session, string email, WorkspaceRole role) =>
        this.Host.RunAsync((IWorkspaceInvitations invitations) =>
            invitations.CreateAsync(Workspace, actor, session, email, role, Token));

    private Task<Guid> SessionAsync(Guid user) =>
        this.Host.QueryAsync(async context =>
        {
            var id = Guid.NewGuid();
            DateTimeOffset now = this.Host.Clock.GetUtcNow();
            context.UserSessions.Add(new UserSessionRecord
            {
                Id = id,
                UserId = user,
                KeyHash = [.. id.ToByteArray(), .. id.ToByteArray()],
                CreatedAt = now,
                ExpiresAt = now.AddHours(1),
                AbsoluteExpiresAt = now.AddHours(1),
            });
            await context.SaveChangesAsync(Token);

            return id;
        });

    private Task<Guid> InvitationIdAsync() =>
        this.Host.QueryAsync(context => context.Invitations.Select(x => x.Id).SingleAsync(Token));

    private Task<Result> RevokeAsync(Guid id) =>
        this.Host.RunAsync((IWorkspaceInvitations invitations) => invitations.RevokeAsync(Workspace, Olga, id, Token));

    private Task<Result<InvitationPreview>> PreviewAsync(string code) =>
        this.Host.RunAsync((IWorkspaceInvitations invitations) => invitations.PreviewAsync(code, Token));

    private Task<Result<ProvisionedAccount>> RegisterAsync(string code, string password = Password) =>
        this.Host.RunAsync((IWorkspaceInvitations invitations) =>
            invitations.RegisterAsync(code, "Carol", password, null, Token));

    private Task<Result<ProvisionedAccount>> AcceptAsync(string code, Guid user) =>
        this.Host.RunAsync((IWorkspaceInvitations invitations) => invitations.AcceptAsync(code, user, null, Token));

    private Task<WorkspaceRole?> RoleAsync(Guid user) =>
        this.Host.QueryAsync(context => context.Memberships
            .Where(x => x.WorkspaceId == Workspace && x.UserId == user)
            .Select(x => (WorkspaceRole?)x.Role)
            .SingleOrDefaultAsync(Token));
}
