using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class KnownDeviceTests : AccountTest
{
    private const string Wrong = "wrong password value";
    private const string Next = "another long password";
    private const int Limit = 5;

    [Fact]
    public async Task Verify_ShouldAdmitAKnownDeviceOnly_WhenAStrangerLockedTheAccount()
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);
        await this.GuessAsync(null, Limit);

        Result<VerifiedCredentials> known = await this.VerifyFromAsync(device, Password);

        Assert.Equal(id, Assert.IsType<VerifiedCredentials>(known.Value).UserId);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(null, Password)).Value);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync("made up", Password)).Value);
    }

    [Fact]
    public async Task Verify_ShouldNotGiveAStrangerNewGuesses_WhenAKnownDeviceSignsIn()
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);
        await this.GuessAsync(null, Limit - 1);

        await this.VerifyFromAsync(device, Password);

        Assert.Equal(Limit - 1, (await this.UserAsync(id)).AccessFailedCount);
        await this.GuessAsync(null, 1);
        DateTimeOffset? lockedUntil = (await this.UserAsync(id)).LockoutEnd;
        Assert.NotNull(lockedUntil);
        await this.VerifyFromAsync(device, Password);
        Assert.Equal(lockedUntil, (await this.UserAsync(id)).LockoutEnd);
    }

    [Fact]
    public async Task Verify_ShouldStopTrustingTheDevice_WhenItsWrongPasswordsReachTheLimit()
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);
        await this.GuessAsync(null, Limit);

        await this.GuessAsync(device, Limit);

        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(device, Password)).Value);
    }

    [Fact]
    public async Task Verify_ShouldCountADevicesWrongPasswordsOnTheDeviceUntilItIsUsedUp()
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);

        await this.GuessAsync(device, Limit);
        Assert.Equal(0, (await this.UserAsync(id)).AccessFailedCount);
        await this.GuessAsync(device, Limit);

        Assert.NotNull((await this.UserAsync(id)).LockoutEnd);
        Assert.Equal(Limit, (await this.DevicesAsync(id)).Single().FailedPasswordChecks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verify_ShouldRefuseTheCorrectPassword_WhenParallelWrongOnesUseUpTheDeviceWhileItIsInFlight(
        bool locked
    )
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);
        await this.GuessAsync(null, locked ? Limit : 0);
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
        Task<Result<VerifiedCredentials>> correct = Task.Run(() => this.VerifyFromAsync(device, Password), Token);
        Assert.True(await checkedPassword.WaitAsync(TimeSpan.FromSeconds(30), Token));

        await Task.WhenAll(Enumerable.Range(0, Limit).Select(_ => this.VerifyFromAsync(device, Wrong)));
        release.Set();

        Assert.Equal(AccountErrors.InvalidCredentials, (await correct).Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verify_ShouldApplyTheAccountsLock_WhenAnotherSignInReplacesTheDeviceMeanwhile(bool locked)
    {
        Guid id = await this.AccountAsync();
        string device = await this.DeviceAsync(id);
        await this.GuessAsync(null, locked ? Limit : 0);
        using var checkedPassword = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        this.Host.Hasher.AfterVerify = _ =>
        {
            checkedPassword.Release();
            release.Wait(TimeSpan.FromSeconds(30), Token);
        };
        Task<Result<VerifiedCredentials>> second = Task.Run(() => this.VerifyFromAsync(device, Password), Token);
        Assert.True(await checkedPassword.WaitAsync(TimeSpan.FromSeconds(30), Token));

        await this.DeviceAsync(id, device);
        release.Set();

        Assert.Equal(locked, (await second).Value is Error);
    }

    [Fact]
    public async Task Verify_ShouldIgnoreTheDevice_WhenItBelongsToAnotherAccountOrHasExpired()
    {
        Guid id = await this.AccountAsync();
        string expired = await this.DeviceAsync(id);
        this.Host.Clock.Advance(TimeSpan.FromDays(90));
        string foreign = await this.DeviceAsync(TestHost.Alice);
        await this.GuessAsync(null, Limit);

        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(foreign, Password)).Value);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(expired, Password)).Value);
    }

    [Fact]
    public async Task Verify_ShouldRunAsManyCommandsForAnUnknownAccountAsForAWrongPassword_WhenADeviceIsSent()
    {
        await this.AccountAsync();
        string foreign = await this.DeviceAsync(TestHost.Alice);

        int wrongPassword = await this.CountCommandsAsync(Email, foreign);
        int unknownAccount = await this.CountCommandsAsync("nobody@example.test", foreign);

        Assert.Equal(wrongPassword, unknownAccount);
    }

    [Fact]
    public async Task SignIn_ShouldReplaceTheDeviceKeyAndStoreOnlyItsHash()
    {
        Guid id = await this.AccountAsync();
        string first = await this.DeviceAsync(id);

        string second = await this.DeviceAsync(id, first);

        Assert.NotEqual(first, second);
        Assert.Single(await this.DevicesAsync(id));
        Assert.DoesNotContain(second, Assert.Single(await this.RowsAsync("known_devices")));
        await this.GuessAsync(null, Limit);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(first, Password)).Value);
        Assert.IsType<VerifiedCredentials>((await this.VerifyFromAsync(second, Password)).Value);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("reset")]
    public async Task Provisioning_ShouldForgetEveryDevice(string change)
    {
        Guid id = await this.AccountAsync();
        await this.DeviceAsync(id);
        await this.DeviceAsync(TestHost.Alice);

        await this.Host.RunAsync((IAccountProvisioning provisioning) => change == "disable"
            ? provisioning.DisableAsync(Email, false, Token)
            : provisioning.ResetPasswordAsync(Email, Next, Token));

        Assert.Empty(await this.DevicesAsync(id));
        Assert.Single(await this.DevicesAsync(TestHost.Alice));
    }

    [Fact]
    public async Task ChangePassword_ShouldForgetOtherDevicesAndTrustTheCurrentOne()
    {
        Guid id = await this.AccountAsync();
        string other = await this.DeviceAsync(id);
        Guid session = (await this.FindAsync(await this.SessionAsync(id)))!.Id;

        Result<IssuedSession> changed = await this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, Password, Next, session, null, Token));

        string current = Assert.IsType<IssuedSession>(changed.Value).Device!.Key;
        await this.GuessAsync(null, Limit);
        Assert.Equal(AccountErrors.InvalidCredentials, (await this.VerifyFromAsync(other, Next)).Value);
        Assert.IsType<VerifiedCredentials>((await this.VerifyFromAsync(current, Next)).Value);
    }

    [Fact]
    public async Task RemoveExpired_ShouldDeleteOnlyExpiredDevices()
    {
        Guid id = await this.AccountAsync();
        await this.DeviceAsync(id);
        this.Host.Clock.Advance(TimeSpan.FromDays(89));
        await this.DeviceAsync(id);
        this.Host.Clock.Advance(TimeSpan.FromDays(1));

        await this.Host.RunAsync((ISessionStore sessions) => sessions.RemoveExpiredAsync(Token));

        Assert.True(Assert.Single(await this.DevicesAsync(id)).ExpiresAt > this.Host.Clock.GetUtcNow());
    }

    private async Task<string> DeviceAsync(Guid userId, string? replaced = null)
    {
        NewSession session = await this.NewSessionAsync(userId) with { DeviceKey = replaced };

        return (await this.SignInAsync(session))!.Device!.Key;
    }

    private Task<Result<VerifiedCredentials>> VerifyFromAsync(string? device, string password, string email = Email) =>
        this.Host.RunAsync((IAccountService accounts) =>
            accounts.VerifyCredentialsAsync(email, password, device, null, Token));

    private async Task GuessAsync(string? device, int count)
    {
        for (int guess = 0; guess < count; guess++)
        {
            await this.VerifyFromAsync(device, Wrong);
        }
    }

    private async Task<int> CountCommandsAsync(string email, string device)
    {
        int before = this.Host.Commands.Count;
        await this.VerifyFromAsync(device, Wrong, email);

        return this.Host.Commands.Count - before;
    }

    private Task<KnownDeviceRecord[]> DevicesAsync(Guid userId) =>
        this.Host.QueryAsync(context => context.KnownDevices.AsNoTracking()
            .Where(x => x.UserId == userId)
            .ToArrayAsync(Token));
}
