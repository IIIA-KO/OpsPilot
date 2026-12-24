using System.Net;
using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class AccountProvisioningTests : AccountTest
{
    private const string SecondEmail = "dan@example.test";
    private const string NewPassword = "another horse battery";

    [Fact]
    public async Task CreateOwnerAndAddUser_ShouldCreateAccountsMembershipsAndAuditRows()
    {
        ProvisionedAccount owner = await this.OwnerAsync();

        ProvisionedAccount member = Assert.IsType<ProvisionedAccount>(
            (await this.AddUserAsync("platform-team", SecondEmail, WorkspaceRole.Viewer)).Value);

        Assert.Equal("platform-team", owner.WorkspaceSlug);
        Assert.Equal(owner.WorkspaceId, member.WorkspaceId);
        Assert.Equal(owner.UserId, await this.VerifiedIdAsync());
        AccountProfile profile = (await this.Host.RunAsync(
            (IAccountService accounts) => accounts.GetProfileAsync(member.UserId, Token)))!;
        Assert.Equal(WorkspaceRole.Viewer, Assert.Single(profile.Workspaces).Role);
        AuditEventRecord[] rows = await this.AuditAsync();
        Assert.Equal(
            [
                "Account.Created", "Account.Created", "Workspace.Created",
                "WorkspaceMembership.Created", "WorkspaceMembership.Created",
            ],
            rows.Select(x => x.Action).Order()
        );
        Assert.All(rows, x => Assert.Equal(AuditActorType.System, x.ActorType));
        Assert.All(await this.RowsAsync("audit_events"), x => Assert.DoesNotContain(Password, x));
    }

    [Fact]
    public async Task CreateOwner_ShouldAddAnotherWorkspaceOnlyForAnotherAccount()
    {
        await this.OwnerAsync();

        Result<ProvisionedAccount> sameEmail = await this.CreateOwnerAsync(Email, "Second");
        Result<ProvisionedAccount> otherEmail = await this.CreateOwnerAsync(SecondEmail, "Second");

        Assert.Equal(AccountErrors.EmailTaken, sameEmail.Value);
        Assert.IsType<ProvisionedAccount>(otherEmail.Value);
    }

    [Fact]
    public async Task CreateOwner_ShouldLeaveNothing_WhenSlugIsTaken()
    {
        await this.OwnerAsync();
        int audit = (await this.AuditAsync()).Length;

        Result<ProvisionedAccount> result = await this.CreateOwnerAsync(SecondEmail, "Platform team");

        Assert.Equal(WorkspaceErrors.SlugTaken, result.Value);
        Assert.DoesNotContain(await this.RowsAsync("users"), x => x.Contains(SecondEmail));
        Assert.Equal(audit, (await this.AuditAsync()).Length);
    }

    [Fact]
    public async Task CreateOwner_ShouldLeaveNothing_WhenAuditRowsCannotBeSaved()
    {
        int users = (await this.RowsAsync("users")).Count;
        int workspaces = (await this.RowsAsync("workspaces")).Count;
        int memberships = (await this.RowsAsync("workspace_memberships")).Count;
        await this.RejectAuditRowsAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => this.CreateOwnerAsync(Email, "Platform team"));

        Assert.Equal(users, (await this.RowsAsync("users")).Count);
        Assert.Equal(workspaces, (await this.RowsAsync("workspaces")).Count);
        Assert.Equal(memberships, (await this.RowsAsync("workspace_memberships")).Count);
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData("Команда", null)]
    [InlineData("Team", "Not A Slug")]
    public async Task CreateOwner_ShouldRejectUnusableNameOrSlug(string name, string? slug)
    {
        Result<ProvisionedAccount> result = await this.CreateOwnerAsync(Email, name, slug);

        Error error = Assert.IsType<Error>(result.Value);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.DoesNotContain(await this.RowsAsync("users"), x => x.Contains(Email));
    }

    [Fact]
    public async Task AddUser_ShouldReturnWorkspaceNotFound_WhenSlugIsUnknown()
    {
        Result<ProvisionedAccount> result = await this.AddUserAsync("missing", SecondEmail, WorkspaceRole.Member);

        Assert.Equal(WorkspaceErrors.NotFound, result.Value);
        Assert.DoesNotContain(await this.RowsAsync("users"), x => x.Contains(SecondEmail));
    }

    [Fact]
    public async Task Disable_ShouldRefuseTheLastActiveOwner_UnlessOwnerlessIsAllowed()
    {
        ProvisionedAccount owner = await this.OwnerAsync();

        Result refused = await this.DisableAsync(Email.ToUpperInvariant(), allowOwnerless: false);

        Assert.Equal(AccountErrors.LastOwner, refused.Value);
        Assert.True((await this.UserAsync(owner.UserId)).IsActive);
        Assert.IsType<Success>((await this.DisableAsync(Email, allowOwnerless: true)).Value);
        Assert.False((await this.UserAsync(owner.UserId)).IsActive);
    }

    [Fact]
    public async Task Disable_ShouldReturnNotFound_WhenEmailIsUnknown()
    {
        Result result = await this.DisableAsync("nobody@example.test", allowOwnerless: false);

        Assert.Equal(AccountErrors.NotFound, result.Value);
    }

    [Fact]
    public async Task Disable_ShouldKeepOneOwner_WhenBothLastOwnersAreDisabledAtOnce()
    {
        ProvisionedAccount first = await this.OwnerAsync();
        ProvisionedAccount second = Assert.IsType<ProvisionedAccount>(
            (await this.AddUserAsync("platform-team", SecondEmail, WorkspaceRole.Owner)).Value);
        Task<Result>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = this.DisableAsync(SecondEmail, allowOwnerless: false);
            await this.WaitUntilBlockedAsync(other);
        });

        Result disabled = await this.DisableAsync(Email, allowOwnerless: false);

        Assert.IsType<Success>(disabled.Value);
        Assert.Equal(AccountErrors.LastOwner, (await other!).Value);
        Assert.False((await this.UserAsync(first.UserId)).IsActive);
        Assert.True((await this.UserAsync(second.UserId)).IsActive);
    }

    [Fact]
    public async Task Enable_ShouldUnlockAndActivateTheAccount()
    {
        Guid id = await this.AccountAsync();
        await this.DisableAsync(Email, allowOwnerless: false);
        await this.LockAsync(id);

        Result result = await this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.EnableAsync($" {Email.ToUpperInvariant()} ", Token));

        Assert.IsType<Success>(result.Value);
        Assert.Equal(id, await this.VerifiedIdAsync());
        AuditEventRecord audit = Assert.Single(await this.AuditAsync(), x => x.Action == "Account.Enabled");
        Assert.Equal((AuditActorType.System, (Guid?)id), (audit.ActorType, audit.ResourceId));
    }

    [Fact]
    public async Task ResetPassword_ShouldReplacePasswordUnlockAndEndEverySession()
    {
        Guid id = await this.AccountAsync();
        string key = await this.SessionAsync(id);
        NewSession verifiedBefore = await this.NewSessionAsync(id);
        await this.LockAsync(id);

        Result result = await this.ResetPasswordAsync(NewPassword);

        Assert.IsType<Success>(result.Value);
        Assert.Equal(id, await this.VerifiedIdAsync(NewPassword));
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyAsync()).Value);
        Assert.Null(await this.FindAsync(key));
        Assert.Null(await this.SignInAsync(verifiedBefore));
        AuditEventRecord audit = Assert.Single(await this.AuditAsync(), x => x.Action == "Account.PasswordReset");
        Assert.Equal((AuditActorType.System, (Guid?)id), (audit.ActorType, audit.ResourceId));
        Assert.All(await this.RowsAsync("audit_events"), x => Assert.DoesNotContain(NewPassword, x));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(AccountLimits.PasswordMaxLength + 1)]
    public async Task ResetPassword_ShouldChangeNothing_WhenPasswordLengthIsNotAllowed(int length)
    {
        Guid id = await this.AccountAsync();
        string key = await this.SessionAsync(id);
        int audit = (await this.AuditAsync()).Length;

        Result result = await this.ResetPasswordAsync(new string('p', length));

        Assert.IsAssignableFrom<Error>(result.Value);
        Assert.Equal(audit, (await this.AuditAsync()).Length);
        Assert.NotNull(await this.FindAsync(key));
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task ResetPassword_ShouldChangeNothing_WhenAuditRowsCannotBeSaved()
    {
        Guid id = await this.AccountAsync();
        string key = await this.SessionAsync(id);
        await this.RejectAuditRowsAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => this.ResetPasswordAsync(NewPassword));

        Assert.NotNull(await this.FindAsync(key));
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task ResetPassword_ShouldKeepADisabledAccountDisabled()
    {
        Guid id = await this.AccountAsync();
        await this.DisableAsync(Email, allowOwnerless: false);

        Result result = await this.ResetPasswordAsync(NewPassword);

        Assert.IsType<Success>(result.Value);
        Assert.False((await this.UserAsync(id)).IsActive);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyAsync(password: NewPassword)).Value);
    }

    [Fact]
    public async Task Register_ShouldCreateAccountAndAuditRowWithoutMembership()
    {
        var client = new ClientInfo(IPAddress.Loopback, "test-agent");

        Result<Guid> result = await this.RegisterAsync(SecondEmail, client);

        Guid id = Assert.IsType<Guid>(result.Value);
        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Account.Created", audit.Action);
        Assert.Equal(id, audit.ActorUserId);
        Assert.Equal(id, audit.ResourceId);
        Assert.Equal(IPAddress.Loopback, audit.IpAddress);
        Assert.DoesNotContain(await this.RowsAsync("workspace_memberships"), x => x.Contains(id.ToString()));
    }

    [Fact]
    public async Task Register_ShouldLeaveNothing_WhenAuditRowsCannotBeSaved()
    {
        await this.RejectAuditRowsAsync();
        int users = (await this.RowsAsync("users")).Count;

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => this.RegisterAsync(SecondEmail, null));

        Assert.Equal(users, (await this.RowsAsync("users")).Count);
    }

    [Fact]
    public async Task Register_ShouldRefuseAPasswordOverTheMaximumLength()
    {
        Result<Guid> result = await this.Host.RunAsync((IAccountService accounts) => accounts.RegisterAsync(
            SecondEmail,
            "Dan",
            new string('p', AccountLimits.PasswordMaxLength + 1),
            null,
            Token
        ));

        Assert.Equal(AccountErrors.InvalidPassword, result.Value);
    }

    private Task<Result> ResetPasswordAsync(string password) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.ResetPasswordAsync(Email, password, Token));

    private Task<int> LockAsync(Guid id) =>
        this.Host.QueryAsync(context => context.Users.Where(x => x.Id == id).ExecuteUpdateAsync(
            setters => setters.SetProperty(x => x.LockoutEnd, this.Host.Clock.GetUtcNow().AddHours(1)),
            Token
        ));

    private Task<Result<Guid>> RegisterAsync(string email, ClientInfo? client) =>
        this.Host.RunAsync((IAccountService accounts) =>
            accounts.RegisterAsync(email, "Dan", Password, client, Token));

    private async Task<ProvisionedAccount> OwnerAsync() =>
        Assert.IsType<ProvisionedAccount>((await this.CreateOwnerAsync(Email, "Platform Team")).Value);

    private Task<Result<ProvisionedAccount>> CreateOwnerAsync(string email, string workspace, string? slug = null) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.CreateOwnerAsync(new NewOwner(email, "Carol", Password, workspace, slug), Token));

    private Task<Result<ProvisionedAccount>> AddUserAsync(string slug, string email, WorkspaceRole role) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.AddUserAsync(new NewMember(email, "Dan", Password, slug, role), Token));

    private Task<Result> DisableAsync(string email, bool allowOwnerless) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.DisableAsync(email, allowOwnerless, Token));
}
