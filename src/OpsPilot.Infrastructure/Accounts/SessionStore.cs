using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class SessionStore : ISessionStore
{
    private const string UserResource = "User";

    private readonly OpsPilotDbContext _context;
    private readonly DbContextOptions<OpsPilotDbContext> _contextOptions;
    private readonly AccountLockoutOptions _lockout;
    private readonly DemoOptions _demo;
    private readonly TimeProvider _timeProvider;

    public SessionStore(
        OpsPilotDbContext context,
        DbContextOptions<OpsPilotDbContext> contextOptions,
        IOptions<AccountLockoutOptions> lockout,
        IOptions<DemoOptions> demo,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._contextOptions = contextOptions;
        this._lockout = lockout.Value;
        this._demo = demo.Value;
        this._timeProvider = timeProvider;
    }

    public async Task<IssuedSession?> SignInAsync(
        NewSession session,
        string? replacedKey,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(session);

        // The password is already checked, so the outcome must be recorded even if the client has gone.
        using CancellationTokenSource recording = DetachedToken.Create(this._timeProvider);
        // A context of its own, so that saving here never saves what the caller has pending.
        await using var context = new OpsPilotDbContext(this._contextOptions);
        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(recording.Token);
        if (!await LockUnchangedUserAsync(context, session, recording.Token))
        {
            this.Audit(context, "Authentication.Failed", AuditOutcome.Failure, null, session.UserId, "AccountChanged", client);
            await context.SaveChangesAsync(recording.Token);
            await transaction.CommitAsync(recording.Token);

            return null;
        }

        if (replacedKey is not null && await DeleteByKeyAsync(context, replacedKey, recording.Token) is { } replaced)
        {
            this.Audit(context, "Authentication.SignedOut", AuditOutcome.Success, replaced, replaced, "Replaced", client);
        }

        if (session.DeviceKey is not null)
        {
            await KnownDevices.DeleteByKeyAsync(context, session.DeviceKey, recording.Token);
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        IssuedDevice? device = session.RememberDevice
            ? KnownDevices.Add(context, session.UserId, now, this._lockout.KnownDeviceLifetime)
            : null;
        string key = SessionKeys.New();
        DateTimeOffset expiresAt = session.ExpiresAt < session.AbsoluteExpiresAt
            ? session.ExpiresAt
            : session.AbsoluteExpiresAt;
        context.UserSessions.Add(new UserSessionRecord
        {
            Id = Guid.CreateVersion7(now),
            KeyHash = SessionKeys.Hash(key),
            UserId = session.UserId,
            CreatedAt = now,
            ExpiresAt = expiresAt,
            AbsoluteExpiresAt = session.AbsoluteExpiresAt,
        });
        this.Audit(context, "Authentication.SignedIn", AuditOutcome.Success, session.UserId, session.UserId, null, client);
        await context.SaveChangesAsync(recording.Token);
        await transaction.CommitAsync(recording.Token);

        return new IssuedSession(key, expiresAt, device);
    }

    public Task<ActiveSession?> FindActiveAsync(string key, CancellationToken cancellationToken)
    {
        return this.Active(key)
            .Select(x => new ActiveSession(x.Id, x.UserId, x.ExpiresAt, x.AbsoluteExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<DateTimeOffset?> RenewAsync(
        string key,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken
    )
    {
        int renewed = await this.Active(key).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.ExpiresAt, x => expiresAt < x.AbsoluteExpiresAt ? expiresAt : x.AbsoluteExpiresAt),
            cancellationToken
        );

        return renewed == 1
            ? await this.Active(key).Select(x => (DateTimeOffset?)x.ExpiresAt).SingleOrDefaultAsync(cancellationToken)
            : null;
    }

    public async Task<bool> SignOutAsync(string key, ClientInfo? client, CancellationToken cancellationToken)
    {
        await using var context = new OpsPilotDbContext(this._contextOptions);
        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(cancellationToken);
        if (await DeleteByKeyAsync(context, key, cancellationToken) is not { } userId)
        {
            return false;
        }

        this.Audit(context, "Authentication.SignedOut", AuditOutcome.Success, userId, userId, null, client);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    public Task<int> DeleteOthersAsync(Guid userId, Guid keptSessionId, CancellationToken cancellationToken)
    {
        return this._context.UserSessions
            .Where(x => x.UserId == userId && x.Id != keptSessionId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        return this._context.UserSessions.Where(x => x.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> RemoveExpiredAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        int sessions = await this._context.UserSessions.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        int devices = await this._context.KnownDevices.Where(x => x.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        return sessions + devices;
    }

    // FOR SHARE waits for a running password change or disable, then tests the row that it committed.
    private static async Task<bool> LockUnchangedUserAsync(
        OpsPilotDbContext context,
        NewSession session,
        CancellationToken cancellationToken
    )
    {
        List<Guid> users = await context.Database
            .SqlQuery<Guid>(
                $"""
                SELECT id AS "Value" FROM users
                WHERE id = {session.UserId} AND is_active AND security_stamp = {session.SecurityStamp}
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        return users.Count == 1;
    }

    private static async Task<Guid?> DeleteByKeyAsync(
        OpsPilotDbContext context,
        string key,
        CancellationToken cancellationToken
    )
    {
        byte[] hash = SessionKeys.Hash(key);
        List<Guid> users = await context.Database
            .SqlQuery<Guid>($"""DELETE FROM user_sessions WHERE key_hash = {hash} RETURNING user_id AS "Value" """)
            .ToListAsync(cancellationToken);

        return users is [Guid userId] ? userId : null;
    }

    private void Audit(
        OpsPilotDbContext context,
        string action,
        AuditOutcome outcome,
        Guid? actorUserId,
        Guid userId,
        string? reason,
        ClientInfo? client
    )
    {
        new AuditWriter(context, this._timeProvider).Add(new AuditEntry(AuditActorType.User, action, outcome)
        {
            ActorUserId = actorUserId,
            ResourceType = UserResource,
            ResourceId = userId,
            Metadata = reason is null ? null : new Dictionary<string, string> { ["reason"] = reason },
            Client = client,
        });
    }

    private IQueryable<UserSessionRecord> Active(string key)
    {
        byte[] hash = SessionKeys.Hash(key);
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        bool isDemo = this._demo.Enabled;

        // Without demo mode nothing would refuse the changes of a visitor who is still signed in.
        return this._context.UserSessions
            .Where(x => x.KeyHash == hash && x.ExpiresAt > now && x.AbsoluteExpiresAt > now)
            .Where(x => this._context.Users.Any(user =>
                user.Id == x.UserId && user.IsActive && (isDemo || user.Email != DemoIdentity.VisitorEmail)));
    }
}
