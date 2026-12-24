using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class PasswordChangeTests : AccountTest
{
    private const string Wrong = "wrong password value";
    private const string Next = "another long password";
    private const int Limit = 5;

    [Fact]
    public async Task ChangePassword_ShouldSucceed_WhenAnonymousSignInsLockedTheAccount()
    {
        (Guid id, Guid session) = await this.SignedInAsync();
        await this.GuessSignInAsync(Limit);
        Assert.NotNull((await this.UserAsync(id)).LockoutEnd);

        Result<IssuedSession> result = await this.ChangeAsync(id, Password, session);

        Assert.IsType<IssuedSession>(result.Value);
        UserRecord user = await this.UserAsync(id);
        Assert.Null(user.LockoutEnd);
        Assert.Equal(0, user.AccessFailedCount);
        Assert.Equal(id, await this.VerifiedIdAsync(Next));
    }

    [Fact]
    public async Task ChangePassword_ShouldEndOnlyThatSession_WhenWrongGuessesReachTheLimit()
    {
        (Guid id, Guid session) = await this.SignedInAsync();
        string other = await this.SessionAsync(id);

        for (int guess = 0; guess < Limit; guess++)
        {
            Assert.Equal(AccountErrors.InvalidCurrentPassword, (await this.ChangeAsync(id, Wrong, session)).Value);
        }

        Assert.Null(await this.SessionRowAsync(session));
        Assert.NotNull(await this.FindAsync(other));
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.ChangeAsync(id, Password, session)).Value);
        AuditEventRecord[] rows = await this.AuditAsync();
        Assert.Equal(Limit, rows.Length);
        Assert.Single(rows, x => x.Metadata!.Contains("SessionEnded", StringComparison.Ordinal));
        Assert.Null((await this.UserAsync(id)).LockoutEnd);
        Assert.Equal(id, await this.VerifiedIdAsync());
    }

    [Fact]
    public async Task ChangePassword_ShouldNotExceedTheLimit_WhenGuessesArriveInParallel()
    {
        (Guid id, Guid session) = await this.SignedInAsync();

        Result<IssuedSession>[] results = await Task.WhenAll(
            Enumerable.Range(0, Limit * 3).Select(_ => this.ChangeAsync(id, Wrong, session)));

        Assert.Equal(Limit, results.Count(x => AccountErrors.InvalidCurrentPassword.Equals(x.Value)));
        Assert.Equal(Limit * 2, results.Count(x => AccountErrors.InvalidCredentials.Equals(x.Value)));
        Assert.Equal(Limit, (await this.AuditAsync()).Length);
        Assert.Null(await this.SessionRowAsync(session));
    }

    [Fact]
    public async Task ChangePassword_ShouldResetTheSessionsCounter_WhenItSucceeds()
    {
        (Guid id, Guid session) = await this.SignedInAsync();
        for (int guess = 0; guess < Limit - 1; guess++)
        {
            await this.ChangeAsync(id, Wrong, session);
        }

        Assert.IsType<IssuedSession>((await this.ChangeAsync(id, Password, session)).Value);

        Assert.Equal(0, (await this.SessionRowAsync(session))!.FailedPasswordChecks);
    }

    [Fact]
    public async Task ChangePassword_ShouldCountTheGuess_WhenTheClientDisconnectsAfterTheCheck()
    {
        (Guid id, Guid session) = await this.SignedInAsync();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Token);
        this.Host.Hasher.AfterVerify = _ => request.Cancel();

        await this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, Wrong, Next, session, null, request.Token));

        Assert.Equal(1, (await this.SessionRowAsync(session))!.FailedPasswordChecks);
        Assert.Equal("Authentication.PasswordChangeFailed", Assert.Single(await this.AuditAsync()).Action);
    }

    [Fact]
    public async Task ChangePassword_ShouldChangeAndRecordIt_WhenTheClientDisconnectsAfterTheCheck()
    {
        (Guid id, Guid session) = await this.SignedInAsync();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Token);
        this.Host.Hasher.AfterVerify = _ => request.Cancel();

        Result<IssuedSession> result = await this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, Password, Next, session, null, request.Token));

        this.Host.Hasher.AfterVerify = null;
        Assert.IsType<IssuedSession>(result.Value);
        Assert.Equal("Authentication.PasswordChanged", Assert.Single(await this.AuditAsync()).Action);
        Assert.Equal(id, await this.VerifiedIdAsync(Next));
    }

    [Theory]
    [InlineData(Email)]
    [InlineData("nobody@example.test")]
    public async Task Verify_ShouldRecordTheFailure_WhenTheClientDisconnectsAfterTheCheck(string email)
    {
        Guid id = await this.AccountAsync();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(Token);
        this.Host.Hasher.AfterVerify = _ => request.Cancel();

        await this.Host.RunAsync((IAccountService accounts) =>
            accounts.VerifyCredentialsAsync(email, Wrong, null, null, request.Token));

        Assert.Equal(email == Email ? 1 : 0, (await this.UserAsync(id)).AccessFailedCount);
        Assert.Equal("Authentication.Failed", Assert.Single(await this.AuditAsync()).Action);
    }

    [Theory]
    [InlineData("UnknownAccount")]
    [InlineData("Disabled")]
    [InlineData("LockedOut")]
    [InlineData("NoPassword")]
    public async Task Verify_ShouldRunAsManyCommandsAsAWrongPassword(string reason)
    {
        Guid id = await this.AccountAsync();
        int wrongPassword = await this.CountCommandsAsync(Email);
        await this.Host.QueryAsync(context => context.Users.Where(x => x.Id == id).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.IsActive, reason != "Disabled")
                .SetProperty(x => x.LockoutEnd, reason == "LockedOut" ? TestHost.Start.AddMinutes(1) : null)
                .SetProperty(x => x.PasswordHash, x => reason == "NoPassword" ? null : x.PasswordHash),
            Token
        ));

        int other = await this.CountCommandsAsync(reason == "UnknownAccount" ? "nobody@example.test" : Email);

        Assert.Equal(wrongPassword, other);
    }

    [Fact]
    public async Task Verify_ShouldRefuseTheCorrectPassword_WhenParallelWrongOnesPassTheLimitWhileItIsInFlight()
    {
        Guid id = await this.AccountAsync();
        using var checkedPassword = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        this.Host.Hasher.AfterVerify = provided =>
        {
            if (provided == Password)
            {
                checkedPassword.Release();
                release.Wait(TimeSpan.FromSeconds(30), Token);
            }
        };
        // It has read the account as unlocked and checked the password, and has written nothing yet.
        Task<Result<VerifiedCredentials>> correct = Task.Run(() => this.VerifyAsync(), Token);
        Assert.True(await checkedPassword.WaitAsync(TimeSpan.FromSeconds(30), Token));

        await Task.WhenAll(Enumerable.Range(0, Limit + 1).Select(_ => this.VerifyAsync(password: Wrong)));
        release.Set();

        Assert.Equal(AccountErrors.InvalidCredentials, (await correct).Value);
        Assert.NotNull((await this.UserAsync(id)).LockoutEnd);
    }

    private async Task<(Guid UserId, Guid SessionId)> SignedInAsync()
    {
        Guid id = await this.AccountAsync();
        string key = await this.SessionAsync(id);

        return (id, (await this.FindAsync(key))!.Id);
    }

    private async Task GuessSignInAsync(int count)
    {
        for (int guess = 0; guess < count; guess++)
        {
            await this.VerifyAsync(password: Wrong);
        }
    }

    private async Task<int> CountCommandsAsync(string email)
    {
        int before = this.Host.Commands.Count;
        await this.VerifyAsync(email, Wrong);

        return this.Host.Commands.Count - before;
    }

    private Task<Result<IssuedSession>> ChangeAsync(Guid id, string current, Guid session) =>
        this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, current, Next, session, null, Token));
}
