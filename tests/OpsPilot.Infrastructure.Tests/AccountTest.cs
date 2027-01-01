using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Accounts;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Tests;

public abstract class AccountTest : DatabaseTest
{
    private protected const string Email = "Carol@Example.test";
    private protected const string Password = "correct horse battery";

    private protected static CancellationToken Token => TestContext.Current.CancellationToken;

    private protected Task<Result<Guid>> CreateAccountAsync(string email = Email, string password = Password) =>
        this.Host.RunAsync((AccountWriter accounts) => accounts.CreateAsync(email, "Carol", password, Token));

    private protected async Task<Guid> AccountAsync() => Assert.IsType<Guid>((await this.CreateAccountAsync()).Value);

    private protected Task<Result<VerifiedCredentials>> VerifyAsync(string email = Email, string password = Password) =>
        this.Host.RunAsync((IAccountService accounts) => accounts.VerifyCredentialsAsync(email, password, null, null, Token));

    // Inserted directly, so that arranging a session adds no audit row.
    private protected async Task<string> SessionAsync(Guid userId, TimeSpan? lifetime = null, TimeSpan? absolute = null)
    {
        NewSession session = await this.NewSessionAsync(userId, lifetime, absolute);
        string key = SessionKeys.New();
        await this.Host.QueryAsync(context =>
        {
            context.UserSessions.Add(new UserSessionRecord
            {
                Id = Guid.CreateVersion7(),
                KeyHash = SessionKeys.Hash(key),
                UserId = userId,
                CreatedAt = this.Host.Clock.GetUtcNow(),
                ExpiresAt = session.ExpiresAt < session.AbsoluteExpiresAt ? session.ExpiresAt : session.AbsoluteExpiresAt,
                AbsoluteExpiresAt = session.AbsoluteExpiresAt,
            });

            return context.SaveChangesAsync(Token);
        });

        return key;
    }

    private protected Task<IssuedSession?> SignInAsync(NewSession session, string? replacedKey = null) =>
        this.Host.RunAsync((ISessionStore sessions) => sessions.SignInAsync(session, replacedKey, null, Token));

    private protected async Task<UserSessionRecord?> SessionRowAsync(Guid id) =>
        await this.Host.QueryAsync(context => context.UserSessions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, Token));

    private protected async Task<NewSession> NewSessionAsync(
        Guid userId,
        TimeSpan? lifetime = null,
        TimeSpan? absolute = null
    ) =>
        new(
            userId,
            (await this.UserAsync(userId)).SecurityStamp!,
            this.Host.Clock.GetUtcNow() + (lifetime ?? TimeSpan.FromHours(1)),
            this.Host.Clock.GetUtcNow() + (absolute ?? TimeSpan.FromHours(8))
        );

    private protected async Task<Guid> VerifiedIdAsync(string password = Password) =>
        Assert.IsType<VerifiedCredentials>((await this.VerifyAsync(password: password)).Value).UserId;

    private protected async Task WaitUntilBlockedAsync(Task other, int waiting = 1)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
            connection
        );
        while ((long)(await command.ExecuteScalarAsync(timeout.Token))! < waiting)
        {
            Assert.False(other.IsCompleted, "The other operation finished without waiting for the lock.");
            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
        }
    }

    private protected Task<ActiveSession?> FindAsync(string key) =>
        this.Host.RunAsync((ISessionStore sessions) => sessions.FindActiveAsync(key, Token));

    private protected Task<UserRecord> UserAsync(Guid id) =>
        this.Host.QueryAsync(context => context.Users.AsNoTracking().SingleAsync(x => x.Id == id, Token));

    private protected Task<AuditEventRecord[]> AuditAsync() =>
        this.Host.QueryAsync(context => context.AuditEvents.AsNoTracking()
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToArrayAsync(Token));

    private protected async Task<List<string>> RowsAsync(string table)
    {
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT row_to_json(t)::text FROM {table} t", connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token);
        List<string> rows = [];
        while (await reader.ReadAsync(Token))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private protected Task<int> RejectAuditRowsAsync() =>
        this.Host.AsOwnerAsync(context => context.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION reject_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'rejected'; END $$;
            CREATE TRIGGER reject_audit BEFORE INSERT ON audit_events FOR EACH ROW EXECUTE FUNCTION reject_audit();
            """,
            Token
        ));
}
