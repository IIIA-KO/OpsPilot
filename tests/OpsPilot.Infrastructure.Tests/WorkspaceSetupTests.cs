using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class WorkspaceSetupTests : AccountTest
{
    private const string OtherEmail = "dan@example.test";

    [Fact]
    public async Task Claim_ShouldCreateTheOwnerAndUseUpTheCode()
    {
        await this.EmptyInstallationAsync();
        string code = await this.CodeAsync();
        Assert.True(await this.IsAvailableAsync());

        Result<ProvisionedAccount> result = await this.ClaimAsync($" {code.Replace("-", " ").ToLowerInvariant()} ");

        ProvisionedAccount account = Assert.IsType<ProvisionedAccount>(result.Value);
        Assert.Equal(account.UserId, await this.VerifiedIdAsync());
        AccountProfile profile = (await this.Host.RunAsync(
            (IAccountService accounts) => accounts.GetProfileAsync(account.UserId, Token)))!;
        Assert.Equal(WorkspaceRole.Owner, Assert.Single(profile.Workspaces).Role);
        Assert.False(await this.IsAvailableAsync());
        Assert.Empty(await this.RowsAsync("setup_codes"));
        AuditEventRecord audit = Assert.Single(await this.AuditAsync(), x => x.Action == "Setup.Completed");
        Assert.Equal((account.UserId, account.WorkspaceId), (audit.ActorUserId, audit.WorkspaceId));
        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(code, OtherEmail)).Value);
    }

    [Fact]
    public async Task CreateCode_ShouldStoreOnlyAHashAndReplaceTheOldCode()
    {
        await this.EmptyInstallationAsync();
        string old = await this.CodeAsync();
        string code = await this.CodeAsync();

        Assert.Matches("^([2-9A-HJKMNP-Z]{5}-){3}[2-9A-HJKMNP-Z]{5}$", code);
        Assert.Single(await this.RowsAsync("setup_codes"));
        Assert.All(
            [.. await this.RowsAsync("setup_codes"), .. await this.RowsAsync("audit_events")],
            row => Assert.DoesNotContain(code, row)
        );
        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(old)).Value);
        Assert.IsType<ProvisionedAccount>((await this.ClaimAsync(code)).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("---")]
    [InlineData("AAAAA-AAAAA-AAAAA-AAAAA")]
    public async Task Claim_ShouldRejectAndAudit_WhenCodeIsWrong(string code)
    {
        await this.EmptyInstallationAsync();
        await this.CodeAsync();

        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(code)).Value);

        Assert.Empty(await this.RowsAsync("users"));
        Assert.Single(await this.AuditAsync(), x => x.Action == "Setup.CodeRejected" && x.Outcome == AuditOutcome.Failure);
    }

    [Fact]
    public async Task Claim_ShouldReject_WhenCodeHasExpired()
    {
        await this.EmptyInstallationAsync();
        string code = await this.CodeAsync();
        this.Host.Clock.Advance(TimeSpan.FromHours(24));

        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(code)).Value);
    }

    [Fact]
    public async Task Claim_ShouldKeepTheCode_WhenTheDetailsAreNotAccepted()
    {
        await this.EmptyInstallationAsync();
        string code = await this.CodeAsync();

        Result<ProvisionedAccount> weak = await this.ClaimAsync(code, password: "short");
        Result<ProvisionedAccount> unnamed = await this.ClaimAsync(code, workspace: "Команда");

        Assert.IsAssignableFrom<Error>(weak.Value);
        Assert.Equal(WorkspaceErrors.InvalidSlug, unnamed.Value);
        Assert.Empty(await this.RowsAsync("users"));
        Assert.IsType<ProvisionedAccount>((await this.ClaimAsync(code)).Value);
    }

    [Fact]
    public async Task Claim_ShouldCreateOneOwner_WhenTwoPeopleUseTheCodeAtOnce()
    {
        await this.EmptyInstallationAsync();
        string code = await this.CodeAsync();
        Task<Result<ProvisionedAccount>>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = this.ClaimAsync(code, OtherEmail, workspace: "Other team");
            await this.WaitUntilBlockedAsync(other);
        });

        Result<ProvisionedAccount> first = await this.ClaimAsync(code);

        Assert.IsType<ProvisionedAccount>(first.Value);
        Assert.Equal(AccountErrors.InvalidSetupCode, (await other!).Value);
        Assert.Single(await this.RowsAsync("users"));
        Assert.Single(await this.RowsAsync("workspaces"));
    }

    [Fact]
    public async Task CreateCode_ShouldLeaveOneCode_WhenTwoAreCreatedAtOnce()
    {
        await this.EmptyInstallationAsync();
        Task<Result<IssuedSetupCode>>? other = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            other = this.CreateCodeAsync();
            await this.WaitUntilBlockedAsync(other);
        });

        string first = await this.CodeAsync();
        string second = Assert.IsType<IssuedSetupCode>((await other!).Value).Code;

        Assert.Single(await this.RowsAsync("setup_codes"));
        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(first)).Value);
        Assert.IsType<ProvisionedAccount>((await this.ClaimAsync(second)).Value);
    }

    [Fact]
    public async Task Claim_ShouldRejectAWrongCodeWithoutWaiting_WhenSetupIsLocked()
    {
        await this.EmptyInstallationAsync();
        await this.CodeAsync();
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT pg_advisory_lock({SetupLock.LockKey})", connection);
        await command.ExecuteNonQueryAsync(Token);

        Result<ProvisionedAccount> result =
            await this.ClaimAsync("AAAAA-AAAAA-AAAAA-AAAAA").WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.Equal(AccountErrors.InvalidSetupCode, result.Value);
    }

    [Fact]
    public async Task Setup_ShouldBeClosed_WhenTheOperatorCreatedAnOwner()
    {
        await this.EmptyInstallationAsync();
        string code = await this.CodeAsync();
        await this.Host.RunAsync((IAccountProvisioning provisioning) =>
            provisioning.CreateOwnerAsync(new NewOwner(OtherEmail, "Dan", Password, "Other team", null), Token));

        Assert.False(await this.IsAvailableAsync());
        Assert.Empty(await this.RowsAsync("setup_codes"));
        Assert.Equal(AccountErrors.InvalidSetupCode, (await this.ClaimAsync(code)).Value);
        Assert.Equal(AccountErrors.SetupFinished, (await this.CreateCodeAsync()).Value);
    }

    private Task<int> EmptyInstallationAsync() =>
        this.Host.AsOwnerAsync(context =>
            context.Database.ExecuteSqlRawAsync("TRUNCATE workspaces, users, audit_events CASCADE", Token));

    private async Task<string> CodeAsync() => Assert.IsType<IssuedSetupCode>((await this.CreateCodeAsync()).Value).Code;

    private Task<Result<IssuedSetupCode>> CreateCodeAsync() =>
        this.Host.RunAsync((ISetupCodeIssuer issuer) => issuer.CreateAsync(Token));

    private Task<bool> IsAvailableAsync() =>
        this.Host.RunAsync((IWorkspaceSetup setup) => setup.IsAvailableAsync(Token));

    private Task<Result<ProvisionedAccount>> ClaimAsync(
        string code,
        string email = Email,
        string password = Password,
        string workspace = "Platform team"
    ) =>
        this.Host.RunAsync((IWorkspaceSetup setup) =>
            setup.ClaimAsync(code, new NewOwner(email, "Carol", password, workspace, null), null, Token));
}
