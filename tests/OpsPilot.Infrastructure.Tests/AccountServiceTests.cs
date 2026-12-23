using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class AccountServiceTests : AccountTest
{
    [Fact]
    public async Task Create_ShouldStoreTrimmedEmailAndHashedPassword_WhenInputIsValid()
    {
        Guid id = Assert.IsType<Guid>((await this.CreateAccountAsync($"  {Email} ")).Value);

        UserRecord user = await this.UserAsync(id);
        Assert.Equal(Email, user.Email);
        Assert.Equal(Email, user.UserName);
        Assert.Equal("CAROL@EXAMPLE.TEST", user.NormalizedEmail);
        Assert.NotNull(user.PasswordHash);
        Assert.NotNull(user.SecurityStamp);
        Assert.True(user.LockoutEnabled);
        Assert.DoesNotContain(Password, Assert.Single(await this.RowsAsync("users"), x => x.Contains(Email)));
    }

    [Theory]
    [InlineData("CAROL@example.TEST")]
    [InlineData(" carol@example.test ")]
    public async Task Create_ShouldReturnConflict_WhenEmailExistsIgnoringCase(string duplicate)
    {
        await this.AccountAsync();

        Result<Guid> result = await this.CreateAccountAsync(duplicate);

        Assert.Equal(AccountErrors.EmailTaken, result.Value);
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenAnotherCreationWinsTheRace()
    {
        Result<Guid>? winner = null;
        this.Host.Saves.BeforeNextSave(async () => winner = await this.CreateAccountAsync(Email.ToUpperInvariant()));

        Result<Guid> loser = await this.CreateAccountAsync();

        Assert.IsType<Guid>(winner!.Value.Value);
        Assert.Equal(AccountErrors.EmailTaken, loser.Value);
        Assert.Single(await this.RowsAsync("users"), x => x.Contains("CAROL@EXAMPLE.TEST"));
    }

    [Fact]
    public async Task Create_ShouldAcceptAddressCharactersAndPasswordsWithoutComposition()
    {
        Result<Guid> result = await this.CreateAccountAsync("o'brien+ops!#@example.test", "aaaaaaaaaaaa");

        Assert.IsType<Guid>(result.Value);
    }

    [Fact]
    public async Task Create_ShouldReturnValidationError_WhenPasswordIsTooShort()
    {
        Result<Guid> result = await this.CreateAccountAsync(password: "elevenchars");

        ValidationError error = Assert.IsType<ValidationError>(result.Value);
        Assert.Equal("Accounts.PasswordTooShort", Assert.Single(error.Errors).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-address")]
    [InlineData("a\0b@example.test")]
    public async Task Create_ShouldReturnInvalidEmail_WhenAddressCannotBeUsed(string email)
    {
        Result<Guid> result = await this.CreateAccountAsync(email);

        Assert.Equal(AccountErrors.InvalidEmail, result.Value);
    }

    [Fact]
    public async Task Verify_ShouldReturnUserId_WhenPasswordIsCorrectAndCaseDiffers()
    {
        Guid id = await this.AccountAsync();

        Result<VerifiedCredentials> result = await this.VerifyAsync(" CAROL@EXAMPLE.TEST ");

        Assert.Equal(new VerifiedCredentials(id, (await this.UserAsync(id)).SecurityStamp!), result.Value);
        Assert.Empty(await this.AuditAsync());
    }

    [Theory]
    [InlineData("UnknownAccount")]
    [InlineData("WrongPassword")]
    [InlineData("Disabled")]
    [InlineData("LockedOut")]
    [InlineData("NoPassword")]
    public async Task Verify_ShouldReturnTheSameFailure_WhateverTheReason(string reason)
    {
        const string SubmittedPassword = "a password typed wrong";
        Guid id = await this.AccountAsync();
        await this.Host.QueryAsync(context => context.Users.Where(x => x.Id == id).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.IsActive, reason != "Disabled")
                .SetProperty(x => x.LockoutEnd, reason == "LockedOut" ? TestHost.Start.AddMinutes(1) : null)
                .SetProperty(x => x.PasswordHash, x => reason == "NoPassword" ? null : x.PasswordHash),
            Token
        ));
        string email = reason == "UnknownAccount" ? "nobody@example.test" : Email;

        Result<VerifiedCredentials> result = await this.VerifyAsync(email, reason == "WrongPassword" ? SubmittedPassword : Password);

        Assert.Equal(AccountErrors.InvalidCredentials, result.Value);
        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Authentication.Failed", audit.Action);
        Assert.Equal(AuditOutcome.Failure, audit.Outcome);
        Assert.Equal(reason == "UnknownAccount" ? null : id, audit.ResourceId);
        Assert.Null(audit.ActorUserId);
        Assert.Contains(reason, audit.Metadata);
        string row = Assert.Single(await this.RowsAsync("audit_events"));
        Assert.DoesNotContain(email, row, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(reason == "WrongPassword" ? SubmittedPassword : Password, row);
    }

    [Theory]
    [InlineData("carol@example.test\0")]
    [InlineData("carol\ud800@example.test")]
    public async Task Verify_ShouldReturnTheSameFailure_WhenEmailCannotBeStored(string email)
    {
        await this.AccountAsync();

        Result<VerifiedCredentials> result = await this.VerifyAsync(email);

        Assert.Equal(AccountErrors.InvalidCredentials, result.Value);
    }

    [Fact]
    public async Task Verify_ShouldLockAccountUntilTheWindowPasses_WhenAttemptsReachTheLimit()
    {
        Guid id = await this.AccountAsync();
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await this.VerifyAsync(password: "wrong password value");
        }

        Assert.Equal(4, (await this.UserAsync(id)).AccessFailedCount);
        Assert.Null((await this.UserAsync(id)).LockoutEnd);

        await this.VerifyAsync(password: "wrong password value");

        Assert.Equal(TestHost.Start.AddMinutes(15), (await this.UserAsync(id)).LockoutEnd);
        this.Host.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyAsync()).Value);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(id, await this.VerifiedIdAsync());
        Assert.Null((await this.UserAsync(id)).LockoutEnd);
    }

    [Fact]
    public async Task Verify_ShouldClearFailedAttempts_WhenPasswordIsCorrect()
    {
        Guid id = await this.AccountAsync();
        await this.VerifyAsync(password: "wrong password value");

        await this.VerifyAsync();

        Assert.Equal(0, (await this.UserAsync(id)).AccessFailedCount);
    }

    [Fact]
    public async Task Verify_ShouldCountEveryFailure_WhenGuessesArriveInParallel()
    {
        Guid id = await this.AccountAsync();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => this.VerifyAsync(password: "wrong password value")));

        Assert.NotNull((await this.UserAsync(id)).LockoutEnd);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyAsync()).Value);
    }

    [Fact]
    public async Task ChangePassword_ShouldDeleteOtherSessionsAndKeepTheCurrentOne()
    {
        Guid id = await this.AccountAsync();
        string current = await this.SessionAsync(id);
        string other = await this.SessionAsync(id);
        Guid keptId = (await this.FindAsync(current))!.Id;
        string? stamp = (await this.UserAsync(id)).SecurityStamp;

        Result<IssuedSession> result = await this.ChangeAsync(id, Password, "another long password", keptId);

        IssuedSession issued = Assert.IsType<IssuedSession>(result.Value);
        Assert.Equal(keptId, (await this.FindAsync(issued.Key))!.Id);
        Assert.Null(await this.FindAsync(current));
        Assert.Null(await this.FindAsync(other));
        Assert.NotEqual(stamp, (await this.UserAsync(id)).SecurityStamp);
        Assert.Equal(id, await this.VerifiedIdAsync("another long password"));
        AuditEventRecord audit = (await this.AuditAsync())[0];
        Assert.Equal("Authentication.PasswordChanged", audit.Action);
        Assert.Equal(id, audit.ActorUserId);
        await this.AssertAuditHoldsNoSecretsAsync(Password, "another long password");
    }

    [Fact]
    public async Task ChangePassword_ShouldCountTheAttemptOnTheSessionOnly_WhenCurrentPasswordIsWrong()
    {
        Guid id = await this.AccountAsync();
        string current = await this.SessionAsync(id);
        string other = await this.SessionAsync(id);
        Guid keptId = (await this.FindAsync(current))!.Id;

        Result<IssuedSession> result =
            await this.ChangeAsync(id, "wrong password value", "another long password", keptId);

        Assert.Equal(AccountErrors.InvalidCurrentPassword, result.Value);
        Assert.Equal(1, (await this.SessionRowAsync(keptId))!.FailedPasswordChecks);
        Assert.Equal(0, (await this.UserAsync(id)).AccessFailedCount);
        Assert.NotNull(await this.FindAsync(current));
        Assert.NotNull(await this.FindAsync(other));
        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Authentication.PasswordChangeFailed", audit.Action);
        Assert.Contains("WrongPassword", audit.Metadata);
        await this.AssertAuditHoldsNoSecretsAsync("wrong password value", "another long password");
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task ChangePassword_ShouldChangeNothing_WhenNewPasswordIsTooShort()
    {
        Guid id = await this.AccountAsync();
        string current = await this.SessionAsync(id);
        string other = await this.SessionAsync(id);

        Result<IssuedSession> result =
            await this.ChangeAsync(id, Password, "short", (await this.FindAsync(current))!.Id);

        ValidationError error = Assert.IsType<ValidationError>(result.Value);
        Assert.Equal("Accounts.PasswordTooShort", Assert.Single(error.Errors).Code);
        Assert.NotNull(await this.FindAsync(current));
        Assert.NotNull(await this.FindAsync(other));
        Assert.Empty(await this.AuditAsync());
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task ChangePassword_ShouldRollBack_WhenAuditRowCannotBeSaved()
    {
        Guid id = await this.AccountAsync();
        string current = await this.SessionAsync(id);
        string other = await this.SessionAsync(id);
        Guid keptId = (await this.FindAsync(current))!.Id;
        await this.RejectAuditRowsAsync();

        await Assert.ThrowsAsync<DbUpdateException>(
            () => this.ChangeAsync(id, Password, "another long password", keptId));

        Assert.NotNull(await this.FindAsync(current));
        Assert.NotNull(await this.FindAsync(other));
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task Disable_ShouldDeleteAllSessionsAndAudit()
    {
        Guid id = await this.AccountAsync();
        await this.SessionAsync(id);
        await this.SessionAsync(id);
        await this.SessionAsync(TestHost.Alice);

        Result result = await this.DisableAsync(id);

        Assert.IsType<Success>(result.Value);
        Assert.False((await this.UserAsync(id)).IsActive);
        Assert.Contains($"\"{TestHost.Alice}\"", Assert.Single(await this.RowsAsync("user_sessions")));
        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Account.Disabled", audit.Action);
        Assert.Equal(AuditActorType.System, audit.ActorType);
        Assert.Equal(id, audit.ResourceId);
    }

    [Fact]
    public async Task Disable_ShouldRollBack_WhenAuditRowCannotBeSaved()
    {
        Guid id = await this.AccountAsync();
        string key = await this.SessionAsync(id);
        await this.RejectAuditRowsAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => this.DisableAsync(id));

        Assert.True((await this.UserAsync(id)).IsActive);
        Assert.NotNull(await this.FindAsync(key));
    }

    [Fact]
    public async Task Disable_ShouldReturnNotFound_WhenAccountDoesNotExist()
    {
        Result result = await this.DisableAsync(Guid.CreateVersion7());

        Assert.Equal(AccountErrors.NotFound, result.Value);
        Assert.Empty(await this.AuditAsync());
    }

    [Fact]
    public async Task Profile_ShouldListOnlyOwnActiveWorkspacesWithRoles()
    {
        AccountProfile profile = (await this.ProfileAsync(TestHost.Alice))!;

        AccountWorkspace workspace = Assert.Single(profile.Workspaces);
        Assert.Equal(TestHost.WorkspaceOne, workspace.WorkspaceId);
        Assert.Equal(WorkspaceRole.Member, workspace.Role);

        await this.Host.QueryAsync(context => context.Workspaces
            .ExecuteUpdateAsync(x => x.SetProperty(w => w.IsActive, false), Token));
        Assert.Empty((await this.ProfileAsync(TestHost.Alice))!.Workspaces);

        await this.DisableAsync(TestHost.Alice);
        Assert.Null(await this.ProfileAsync(TestHost.Alice));
    }

    [Fact]
    public void Options_ShouldComeFromConfiguration()
    {
        using ServiceProvider provider = Services(("Authentication:Password:RequiredLength", "16"),
            ("Authentication:Lockout:MaxFailedAccessAttempts", "3"));

        Assert.Equal(16, provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password.RequiredLength);
        Assert.Equal(3, provider.GetRequiredService<IOptions<AccountLockoutOptions>>().Value.MaxFailedAccessAttempts);
    }

    [Theory]
    [InlineData("Authentication:Password:RequiredLength", "4")]
    [InlineData("Authentication:Lockout:MaxFailedAccessAttempts", "0")]
    [InlineData("Authentication:Lockout:LockoutMinutes", "0")]
    public async Task Options_ShouldFailStartupValidation_WhenOutOfRange(string key, string value)
    {
        using ServiceProvider provider = Services((key, value));

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(Token));
    }

    private async Task AssertAuditHoldsNoSecretsAsync(params string[] passwords)
    {
        List<string> rows = await this.RowsAsync("audit_events");
        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.DoesNotContain(Email, row, StringComparison.OrdinalIgnoreCase);
            Assert.All(passwords, password => Assert.DoesNotContain(password, row));
        });
    }

    private static ServiceProvider Services(params (string Key, string Value)[] settings) =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(settings.ToDictionary(x => x.Key, x => (string?)x.Value))
                .Build())
            .AddPersistence()
            .AddAccountAccess()
            .Configure<PersistenceOptions>(options => options.ConnectionString = "Host=localhost")
            .BuildServiceProvider();

    private Task<Result<IssuedSession>> ChangeAsync(Guid id, string current, string next, Guid keptSessionId) =>
        this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, current, next, keptSessionId, null, Token));

    private Task<Result> DisableAsync(Guid id) =>
        this.Host.RunAsync((AccountWriter accounts) => accounts.DisableAsync(id, false, Token));

    private Task<AccountProfile?> ProfileAsync(Guid id) =>
        this.Host.RunAsync((IAccountService accounts) => accounts.GetProfileAsync(id, Token));
}
