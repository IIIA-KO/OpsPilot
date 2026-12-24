using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class MembershipTests : AccountTest
{
    private const string Slug = "platform-team";
    private const string SecondEmail = "dan@example.test";

    [Fact]
    public async Task AddMember_ShouldJoinAnExistingAccountOnceAndAudit()
    {
        Guid workspace = await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);

        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Result added = await this.AddAsync($" {SecondEmail.ToUpperInvariant()} ", Slug, WorkspaceRole.Viewer);
        Result again = await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Owner);

        Assert.IsType<Success>(added.Value);
        Assert.Equal(WorkspaceErrors.AlreadyMember, again.Value);
        Assert.Equal(WorkspaceRole.Viewer, await this.RoleAsync(SecondEmail));
        AuditEventRecord audit = await this.LastAuditAsync();
        Assert.Equal(("WorkspaceMembership.Created", (Guid?)workspace), (audit.Action, audit.WorkspaceId));
        Assert.Contains("Viewer", audit.Metadata);
    }

    [Fact]
    public async Task ChangeRole_ShouldReplaceTheRoleAndAuditBothRoles()
    {
        Guid workspace = await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);
        await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Viewer);

        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Result changed = await this.ChangeAsync(SecondEmail, WorkspaceRole.Admin);

        Assert.IsType<Success>(changed.Value);
        Assert.Equal(WorkspaceRole.Admin, await this.RoleAsync(SecondEmail));
        AuditEventRecord audit = await this.LastAuditAsync();
        Assert.Equal(("WorkspaceMembership.RoleChanged", (Guid?)workspace), (audit.Action, audit.WorkspaceId));
        Assert.Contains("\"previousRole\": \"Viewer\"", audit.Metadata);
        Assert.Contains("\"role\": \"Admin\"", audit.Metadata);
    }

    [Fact]
    public async Task RemoveMember_ShouldDeleteOnlyThatMembershipAndAudit()
    {
        Guid workspace = await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);
        await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Member);
        int memberships = (await this.RowsAsync("workspace_memberships")).Count;

        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Result removed = await this.RemoveAsync(SecondEmail);

        Assert.IsType<Success>(removed.Value);
        Assert.Null(await this.RoleAsync(SecondEmail));
        Assert.Equal(memberships - 1, (await this.RowsAsync("workspace_memberships")).Count);
        AuditEventRecord audit = await this.LastAuditAsync();
        Assert.Equal(("WorkspaceMembership.Removed", (Guid?)workspace), (audit.Action, audit.WorkspaceId));
    }

    [Fact]
    public async Task Change_ShouldRefuseTheLastActiveOwner()
    {
        await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);
        await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Owner);
        await this.DisableAsync(SecondEmail);

        Assert.Equal(AccountErrors.LastOwner, (await this.ChangeAsync(Email, WorkspaceRole.Admin)).Value);
        Assert.Equal(AccountErrors.LastOwner, (await this.RemoveAsync(Email)).Value);
        Assert.IsType<Success>((await this.ChangeAsync(Email, WorkspaceRole.Owner)).Value);
        Assert.Equal(WorkspaceRole.Owner, await this.RoleAsync(Email));
    }

    [Theory]
    [InlineData("demote")]
    [InlineData("remove")]
    [InlineData("disable")]
    public async Task Change_ShouldKeepOneOwner_WhenTheOtherOwnerIsDemotedAtOnce(string change)
    {
        await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);
        await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Owner);
        Task<Result>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = change switch
            {
                "demote" => this.ChangeAsync(SecondEmail, WorkspaceRole.Member),
                "remove" => this.RemoveAsync(SecondEmail),
                _ => this.DisableAsync(SecondEmail),
            };
            await this.WaitUntilBlockedAsync(other);
        });

        Result first = await this.ChangeAsync(Email, WorkspaceRole.Admin);

        Assert.IsType<Success>(first.Value);
        Assert.Equal(AccountErrors.LastOwner, (await other!).Value);
        Assert.Equal(WorkspaceRole.Owner, await this.RoleAsync(SecondEmail));
    }

    [Fact]
    public async Task Promotion_ShouldWait_WhileTheAccountIsBeingDisabled()
    {
        await this.OwnerAsync();
        await this.Host.RunAsync((IAccountProvisioning provisioning) => provisioning.CreateOwnerAsync(
            new NewOwner(SecondEmail, "Dan", Password, "Second", null), Token));
        await this.AddAsync(Email, "second", WorkspaceRole.Owner);
        await this.AddAsync(SecondEmail, Slug, WorkspaceRole.Member);
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(Token);
        await using NpgsqlTransaction holder = await connection.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand(
            "SELECT 1 FROM workspaces WHERE slug = 'second' FOR UPDATE", connection, holder);
        await hold.ExecuteNonQueryAsync(Token);

        Task<Result> disabling = this.DisableAsync(SecondEmail);
        await this.WaitUntilBlockedAsync(disabling);
        Task<Result> promotion = this.ChangeAsync(SecondEmail, WorkspaceRole.Owner);
        await this.WaitUntilBlockedAsync(promotion, waiting: 2);
        await holder.RollbackAsync(Token);

        Assert.IsType<Success>((await disabling).Value);
        await promotion;
        Assert.Equal(AccountErrors.LastOwner, (await this.RemoveAsync(Email)).Value);
    }

    [Fact]
    public async Task Change_ShouldNameWhatIsMissing()
    {
        await this.OwnerAsync();
        await this.CreateAccountAsync(SecondEmail);

        Assert.Equal(AccountErrors.NotFound, (await this.RemoveAsync("nobody@example.test")).Value);
        Assert.Equal(WorkspaceErrors.MemberNotFound, (await this.RemoveAsync(SecondEmail)).Value);
        Assert.Equal(WorkspaceErrors.MemberNotFound, (await this.ChangeAsync(SecondEmail, WorkspaceRole.Admin)).Value);
        Assert.Equal(WorkspaceErrors.NotFound, (await this.AddAsync(SecondEmail, "missing", WorkspaceRole.Admin)).Value);
        Assert.Equal(WorkspaceErrors.NotFound, (await this.AddAsync(SecondEmail, "Not A Slug", WorkspaceRole.Admin)).Value);
    }

    private async Task<AuditEventRecord> LastAuditAsync() => (await this.AuditAsync())[^1];

    private async Task<Guid> OwnerAsync() =>
        Assert.IsType<ProvisionedAccount>((await this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.CreateOwnerAsync(new NewOwner(Email, "Carol", Password, "Platform Team", null), Token))).Value)
            .WorkspaceId;

    private Task<Result> AddAsync(string email, string slug, WorkspaceRole role) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.AddMemberAsync(email, slug, role, Token));

    private Task<Result> ChangeAsync(string email, WorkspaceRole role) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.ChangeRoleAsync(email, Slug, role, Token));

    private Task<Result> RemoveAsync(string email) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) => provisioning.RemoveMemberAsync(email, Slug, Token));

    private Task<Result> DisableAsync(string email) =>
        this.Host.RunAsync((IAccountProvisioning provisioning) => provisioning.DisableAsync(email, false, Token));

    private Task<WorkspaceRole?> RoleAsync(string email) =>
        this.Host.QueryAsync(context => (
            from membership in context.Memberships
            join workspace in context.Workspaces on membership.WorkspaceId equals workspace.Id
            join user in context.Users on membership.UserId equals user.Id
            where workspace.Slug == Slug && user.Email == email
            select (WorkspaceRole?)membership.Role
        ).SingleOrDefaultAsync(Token));
}
