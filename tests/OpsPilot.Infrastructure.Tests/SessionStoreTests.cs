using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public sealed class SessionStoreTests : AccountTest
{
    [Fact]
    public async Task Create_ShouldStoreOnlyTheHashOfTheKey()
    {
        string key = (await this.SignInAsync(await this.NewSessionAsync(TestHost.Alice)))!.Key;

        UserSessionRecord row = await this.Host.QueryAsync(context => context.UserSessions.AsNoTracking().SingleAsync(Token));
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(key)), row.KeyHash);
        string stored = Assert.Single(await this.RowsAsync("user_sessions"));
        Assert.DoesNotContain(key, stored);
        Assert.DoesNotContain(Convert.ToHexStringLower(Encoding.UTF8.GetBytes(key)), stored);
        Assert.Equal(7, row.Id.Version);
    }

    [Fact]
    public async Task FindActive_ShouldReturnTheSessionUntilItExpires()
    {
        string key = await this.SessionAsync(TestHost.Alice);

        ActiveSession session = (await this.FindAsync(key))!;

        Assert.Equal(TestHost.Alice, session.UserId);
        Assert.Equal(TestHost.Start.AddHours(1), session.ExpiresAt);
        Assert.Null(await this.FindAsync("unknown"));
        this.Host.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Null(await this.FindAsync(key));
    }

    [Fact]
    public async Task FindActive_ShouldReturnNothing_WhenUserIsInactive()
    {
        string key = await this.SessionAsync(TestHost.Alice);
        await this.Host.QueryAsync(context => context.Users
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.IsActive, false), Token));

        Assert.Null(await this.FindAsync(key));
        Assert.Null(await this.RenewAsync(key, TimeSpan.FromHours(2)));
    }

    [Fact]
    public async Task Renew_ShouldExtendTheSessionUpToTheAbsoluteCap()
    {
        string key = await this.SessionAsync(TestHost.Alice, absolute: TimeSpan.FromHours(3));

        Assert.Equal(TestHost.Start.AddHours(2), await this.RenewAsync(key, TimeSpan.FromHours(2)));
        Assert.Equal(TestHost.Start.AddHours(2), (await this.FindAsync(key))!.ExpiresAt);
        Assert.Equal(TestHost.Start.AddHours(3), await this.RenewAsync(key, TimeSpan.FromHours(10)));
        Assert.Equal(TestHost.Start.AddHours(3), (await this.FindAsync(key))!.ExpiresAt);

        this.Host.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Null(await this.FindAsync(key));
        Assert.Null(await this.RenewAsync(key, TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task Create_ShouldCapExpiryAtTheAbsoluteExpiry()
    {
        IssuedSession issued = (await this.SignInAsync(
            await this.NewSessionAsync(TestHost.Alice, TimeSpan.FromHours(9), TimeSpan.FromHours(2))))!;
        string key = issued.Key;

        Assert.Equal(TestHost.Start.AddHours(2), issued.ExpiresAt);
        Assert.Equal(TestHost.Start.AddHours(2), (await this.FindAsync(key))!.ExpiresAt);
        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => this.Host.QueryAsync(context =>
            context.Database.ExecuteSqlRawAsync(
                "UPDATE user_sessions SET expires_at = absolute_expires_at + interval '1 second'",
                Token
            )));
        Assert.Equal("ck_user_session_expiration", exception.ConstraintName);
    }

    [Fact]
    public async Task Renew_ShouldNotRecreateTheSession_WhenItWasDeleted()
    {
        string key = await this.SessionAsync(TestHost.Alice);
        Assert.True(await this.Host.RunAsync((ISessionStore sessions) => sessions.SignOutAsync(key, null, Token)));

        Assert.Null(await this.RenewAsync(key, TimeSpan.FromHours(2)));
        Assert.Empty(await this.RowsAsync("user_sessions"));
    }

    [Fact]
    public async Task DeleteAndRemoveExpired_ShouldRemoveOnlyTheMatchingSessions()
    {
        string expired = await this.SessionAsync(TestHost.Alice, TimeSpan.FromMinutes(1));
        string kept = await this.SessionAsync(TestHost.Alice);
        await this.SessionAsync(TestHost.Bob);
        this.Host.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, await this.Host.RunAsync((ISessionStore sessions) => sessions.RemoveExpiredAsync(Token)));
        Assert.Equal(1, await this.Host.RunAsync((ISessionStore sessions) => sessions.DeleteAllAsync(TestHost.Bob, Token)));
        Assert.Null(await this.FindAsync(expired));
        Assert.NotNull(await this.FindAsync(kept));
    }

    [Fact]
    public async Task SignIn_ShouldWriteItsAuditRowWithTheSession()
    {
        NewSession session = await this.NewSessionAsync(TestHost.Alice);
        var client = new ClientInfo(IPAddress.Parse("2001:db8::1"), new string('a', 600));

        await this.Host.RunAsync((ISessionStore sessions) => sessions.SignInAsync(session, null, client, Token));

        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Authentication.SignedIn", audit.Action);
        Assert.Equal(TestHost.Alice, audit.ActorUserId);
        Assert.Equal(client.IpAddress, audit.IpAddress);
        Assert.Equal(500, audit.UserAgent!.Length);
        Assert.Equal(TestHost.Start, audit.CreatedAt);
    }

    [Fact]
    public async Task SignInAndSignOut_ShouldNotSaveOrDropWhatTheCallerHasPending()
    {
        NewSession session = await this.NewSessionAsync(TestHost.Alice);

        await this.Host.RunAsync(async (IServiceProvider services) =>
        {
            services.GetRequiredService<IAuditWriter>().Add(Pending());
            ISessionStore sessions = services.GetRequiredService<ISessionStore>();
            IssuedSession issued = (await sessions.SignInAsync(session, null, null, Token))!;
            await sessions.SignOutAsync(issued.Key, null, Token);
            await sessions.SignOutAsync("unknown", null, Token);
            Assert.DoesNotContain(await this.AuditAsync(), x => x.Action == "Test.Pending");

            return await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Token);
        });

        Assert.Equal(
            ["Authentication.SignedIn", "Authentication.SignedOut", "Test.Pending"],
            (await this.AuditAsync()).Select(x => x.Action).Order(StringComparer.Ordinal)
        );
    }

    [Theory]
    [InlineData("changed stamp")]
    [InlineData("disabled user")]
    [InlineData("unknown user")]
    public async Task SignIn_ShouldReturnNothingAndAuditTheRefusal_WhenUserNoLongerMatches(string problem)
    {
        NewSession session = await this.NewSessionAsync(TestHost.Alice);
        await this.Host.QueryAsync(context => context.Users.Where(x => x.Id == TestHost.Alice).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.SecurityStamp, x => problem == "changed stamp" ? "new" : x.SecurityStamp)
                .SetProperty(x => x.IsActive, problem != "disabled user"),
            Token
        ));
        if (problem == "unknown user")
        {
            session = session with { UserId = Guid.CreateVersion7() };
        }

        Assert.Null(await this.SignInAsync(session));

        AuditEventRecord audit = Assert.Single(await this.AuditAsync());
        Assert.Equal("Authentication.Failed", audit.Action);
        Assert.Equal(AuditOutcome.Failure, audit.Outcome);
        Assert.Null(audit.ActorUserId);
        Assert.Equal(session.UserId, audit.ResourceId);
        Assert.Contains("AccountChanged", audit.Metadata);
        Assert.Empty(await this.RowsAsync("user_sessions"));
    }

    [Fact]
    public async Task SignIn_ShouldRecordTheRefusal_WhenTheClientHasDisconnected()
    {
        NewSession session = await this.NewSessionAsync(TestHost.Alice) with { SecurityStamp = "stale" };

        IssuedSession? issued = await this.Host.RunAsync((ISessionStore sessions) =>
            sessions.SignInAsync(session, null, null, new CancellationToken(canceled: true)));

        Assert.Null(issued);
        Assert.Equal("Authentication.Failed", Assert.Single(await this.AuditAsync()).Action);
    }

    [Fact]
    public async Task SignIn_ShouldCreateAndRecordTheSession_WhenTheClientHasDisconnected()
    {
        string held = await this.SessionAsync(TestHost.Alice);
        NewSession session = await this.NewSessionAsync(TestHost.Bob);

        IssuedSession? issued = await this.Host.RunAsync((ISessionStore sessions) =>
            sessions.SignInAsync(session, held, null, new CancellationToken(canceled: true)));

        Assert.NotNull(await this.FindAsync(issued!.Key));
        Assert.Contains(await this.AuditAsync(), x => x.Action == "Authentication.SignedIn");
        Assert.Contains(await this.AuditAsync(), x => x.Action == "Authentication.SignedOut");
    }

    [Fact]
    public async Task SignIn_ShouldAuditTheSignOutOfTheReplacedSessionsUser()
    {
        string held = await this.SessionAsync(TestHost.Alice);

        await this.SignInAsync(await this.NewSessionAsync(TestHost.Bob), held);

        AuditEventRecord[] rows = await this.AuditAsync();
        AuditEventRecord signedOut = Assert.Single(rows, x => x.Action == "Authentication.SignedOut");
        Assert.Equal(TestHost.Alice, signedOut.ActorUserId);
        Assert.Equal(TestHost.Alice, signedOut.ResourceId);
        Assert.Contains("Replaced", signedOut.Metadata);
        Assert.Equal(TestHost.Bob, Assert.Single(rows, x => x.Action == "Authentication.SignedIn").ActorUserId);
        Assert.Null(await this.FindAsync(held));
    }

    [Fact]
    public async Task SignIn_ShouldAuditNoSignOut_WhenTheHeldSessionIsGone()
    {
        await this.SignInAsync(await this.NewSessionAsync(TestHost.Alice), "unknown");

        Assert.Equal("Authentication.SignedIn", Assert.Single(await this.AuditAsync()).Action);
    }

    [Fact]
    public async Task SignOut_ShouldReportNothingAndAuditNothing_WhenSessionIsGone()
    {
        Assert.False(await this.Host.RunAsync((ISessionStore sessions) => sessions.SignOutAsync("unknown", null, Token)));
        Assert.Empty(await this.AuditAsync());
    }

    [Theory]
    [InlineData("password change")]
    [InlineData("disable")]
    public async Task Create_ShouldReturnNothing_WhenTheAccountChangeCommitsFirst(string change)
    {
        Guid id = await this.AccountAsync();
        Guid keptId = (await this.FindAsync(await this.SessionAsync(id)))!.Id;
        NewSession session = await this.NewSessionAsync(id);
        Task<IssuedSession?>? creation = null;

        async Task StartCreationAsync()
        {
            creation = this.SignInAsync(session);
            await this.WaitUntilBlockedAsync(creation);
        }

        // A password change saves twice: UserManager first, then the audit row, after the user row is locked.
        this.Host.Saves.BeforeNextSave(change == "disable"
            ? StartCreationAsync
            : () =>
            {
                this.Host.Saves.BeforeNextSave(StartCreationAsync);
                return Task.CompletedTask;
            });
        await this.ChangeAccountAsync(change, id, keptId);

        Assert.Null(await creation!);
        Assert.Equal(change == "disable" ? 0 : 1, (await this.RowsAsync("user_sessions")).Count);
    }

    [Theory]
    [InlineData("password change")]
    [InlineData("disable")]
    public async Task AccountChange_ShouldDeleteTheSession_WhenItIsCreatedFirst(string change)
    {
        Guid id = await this.AccountAsync();
        Guid keptId = (await this.FindAsync(await this.SessionAsync(id)))!.Id;
        NewSession session = await this.NewSessionAsync(id);
        Task? changing = null;
        this.Host.Saves.BeforeNextSave(async () =>
        {
            changing = this.ChangeAccountAsync(change, id, keptId);
            await this.WaitUntilBlockedAsync(changing);
        });

        IssuedSession? issued = await this.SignInAsync(session);
        await changing!;

        Assert.NotNull(issued);
        Assert.Null(await this.FindAsync(issued.Key));
        Assert.Equal(change == "disable" ? 0 : 1, (await this.RowsAsync("user_sessions")).Count);
    }

    private async Task ChangeAccountAsync(string change, Guid id, Guid keptId)
    {
        if (change == "disable")
        {
            Result disabled = await this.Host.RunAsync((AccountWriter accounts) =>
                accounts.DisableAsync(id, false, Token));
            Assert.IsType<Success>(disabled.Value);

            return;
        }

        Result<IssuedSession> changed = await this.Host.RunAsync((IAccountService accounts) =>
            accounts.ChangePasswordAsync(id, Password, "another long password", keptId, null, Token));
        Assert.IsType<IssuedSession>(changed.Value);
    }

    private static AuditEntry Pending() => new(AuditActorType.System, "Test.Pending", AuditOutcome.Success);

    private Task<DateTimeOffset?> RenewAsync(string key, TimeSpan fromStart) =>
        this.Host.RunAsync((ISessionStore sessions) => sessions.RenewAsync(key, TestHost.Start + fromStart, Token));
}
