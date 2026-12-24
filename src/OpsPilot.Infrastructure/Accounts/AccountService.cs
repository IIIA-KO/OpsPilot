using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class AccountService : IAccountService
{
    private const string UserResource = "User";
    private const string ReasonKey = "reason";

    private readonly OpsPilotDbContext _context;
    private readonly UserManager<UserRecord> _userManager;
    private readonly AccountWriter _accounts;
    private readonly ISessionStore _sessions;
    private readonly IAuditWriter _audit;
    private readonly DummyPasswordHash _dummyHash;
    private readonly AccountLockoutOptions _lockout;
    private readonly TimeProvider _timeProvider;

    public AccountService(
        OpsPilotDbContext context,
        UserManager<UserRecord> userManager,
        AccountWriter accounts,
        ISessionStore sessions,
        IAuditWriter audit,
        DummyPasswordHash dummyHash,
        IOptions<AccountLockoutOptions> lockout,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._userManager = userManager;
        this._accounts = accounts;
        this._sessions = sessions;
        this._audit = audit;
        this._dummyHash = dummyHash;
        this._lockout = lockout.Value;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> RegisterAsync(
        string email,
        string displayName,
        string password,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<Guid> created = await this._accounts.CreateAsync(email, displayName, password, cancellationToken);
        if (created is not Guid userId)
        {
            return created;
        }

        this._audit.Add(new AuditEntry(AuditActorType.User, "Account.Created", AuditOutcome.Success)
        {
            ActorUserId = userId,
            ResourceType = UserResource,
            ResourceId = userId,
            Client = client,
        });
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return userId;
    }

    public async Task<Result<VerifiedCredentials>> VerifyCredentialsAsync(
        string email,
        string password,
        string? deviceKey,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);

        IPasswordHasher<UserRecord> hasher = this._userManager.PasswordHasher;
        string dummyHash = this._dummyHash.Get(hasher);
        UserRecord? user = await this.FindByEmailAsync(email.Trim(), cancellationToken);

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        Guid? deviceId = deviceKey is null
            ? null
            : await this.FindDeviceAsync(deviceKey, user?.Id ?? Guid.Empty, now, cancellationToken);

        // An unknown, disabled, locked or password-less account costs one hash and as many commands as a wrong password.
        PasswordVerificationResult verification = hasher.VerifyHashedPassword(
            user ?? new UserRecord(),
            user?.PasswordHash ?? dummyHash,
            password
        );

        string? failure = user switch
        {
            null => "UnknownAccount",
            { IsActive: false } => "Disabled",
            _ when deviceId is null && user.LockoutEnd > now => "LockedOut",
            { PasswordHash: null } => "NoPassword",
            _ when verification == PasswordVerificationResult.Failed => "WrongPassword",
            _ => null,
        };

        using CancellationTokenSource recording = DetachedToken.Create(this._timeProvider);
        if (user is not null && failure is null)
        {
            // A known device leaves the account's own count alone: clearing it would hand a guesser new attempts.
            bool admitted = deviceId is { } known && await this.ClearDeviceFailuresAsync(known, recording.Token);
            if (!admitted && (deviceId is not { } used || !await this.DeviceExistsAsync(used, recording.Token)))
            {
                admitted = await this.ClearFailuresAsync(user.Id, now, recording.Token);
            }

            if (admitted)
            {
                if (verification == PasswordVerificationResult.SuccessRehashNeeded)
                {
                    await this.RehashAsync(user, password, recording.Token);
                }

                return new VerifiedCredentials(user.Id, user.SecurityStamp!);
            }

            failure = "LockedOut";
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(recording.Token);
        // Matches no row unless the password was wrong.
        Guid guessedId = failure == "WrongPassword" ? user!.Id : Guid.Empty;
        // User before device: a password reset locks in the same order.
        await this._accounts.LockAsync(guessedId, recording.Token);
        bool countedOnDevice = deviceId is { } device
            && guessedId != Guid.Empty
            && await this.CountDeviceFailureAsync(device, recording.Token);
        if (!countedOnDevice)
        {
            await this.CountFailureAsync(guessedId, now, recording.Token);
        }

        this.AddFailure("Authentication.Failed", user?.Id, null, failure!, client);
        await this._context.SaveChangesAsync(recording.Token);
        await transaction.CommitAsync(recording.Token);

        return AccountErrors.InvalidCredentials;
    }

    public async Task<Result<IssuedSession>> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        Guid keptSessionId,
        ClientInfo? client,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(currentPassword);
        ArgumentNullException.ThrowIfNull(newPassword);

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        // User before session, the order disabling uses. The locks make parallel guesses take turns.
        UserRecord? user = (await this._context.Users
            .FromSql($"SELECT * FROM users WHERE id = {userId} AND is_active FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
        UserSessionRecord? session = (await this._context.UserSessions
            .FromSql($"""
                SELECT * FROM user_sessions
                WHERE id = {keptSessionId} AND user_id = {userId} AND expires_at > {now}
                FOR UPDATE
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (user is null || session is null)
        {
            return AccountErrors.InvalidCredentials;
        }

        user.UpdatedAt = now;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        IdentityResult result = await this._userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        using CancellationTokenSource recording = DetachedToken.Create(this._timeProvider);
        IQueryable<UserSessionRecord> kept = this._context.UserSessions.Where(x => x.Id == keptSessionId);
        if (result.Succeeded)
        {
            string key = SessionKeys.New();
            byte[] hash = SessionKeys.Hash(key);
            await kept.ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.KeyHash, hash)
                    .SetProperty(x => x.FailedPasswordChecks, 0),
                recording.Token
            );
            await this._sessions.DeleteOthersAsync(userId, keptSessionId, recording.Token);
            await KnownDevices.DeleteAllAsync(this._context, userId, recording.Token);
            IssuedDevice device = KnownDevices.Add(this._context, userId, now, this._lockout.KnownDeviceLifetime);
            this._audit.Add(new AuditEntry(AuditActorType.User, "Authentication.PasswordChanged", AuditOutcome.Success)
            {
                ActorUserId = userId,
                ResourceType = UserResource,
                ResourceId = userId,
                Client = client,
            });
            await this._context.SaveChangesAsync(recording.Token);
            await transaction.CommitAsync(recording.Token);

            return new IssuedSession(key, session.ExpiresAt, device);
        }

        this._context.ChangeTracker.Clear();
        if (result.Errors.All(x => x.Code != nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            return IdentityErrors.From(result, this._userManager.Options.Password.RequiredLength);
        }

        await kept.ExecuteUpdateAsync(
            setters => setters.SetProperty(x => x.FailedPasswordChecks, x => x.FailedPasswordChecks + 1),
            recording.Token
        );
        bool ended = session.FailedPasswordChecks + 1 >= this._lockout.MaxFailedAccessAttempts;
        if (ended)
        {
            await kept.ExecuteDeleteAsync(recording.Token);
        }

        this.AddFailure(
            "Authentication.PasswordChangeFailed",
            userId,
            userId,
            ended ? "SessionEnded" : "WrongPassword",
            client
        );
        await this._context.SaveChangesAsync(recording.Token);
        await transaction.CommitAsync(recording.Token);

        return AccountErrors.InvalidCurrentPassword;
    }

    public async Task<AccountProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        UserRecord? user = await this._context.Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == userId && x.IsActive, cancellationToken);
        if (user is null)
        {
            return null;
        }

        List<AccountWorkspace> workspaces = await (
            from membership in this._context.Memberships
            join workspace in this._context.Workspaces on membership.WorkspaceId equals workspace.Id
            where membership.UserId == userId && workspace.IsActive
            orderby workspace.Name, workspace.Id
            select new AccountWorkspace(workspace.Id, workspace.Name, workspace.Slug, membership.Role)
        ).ToListAsync(cancellationToken);

        return new AccountProfile(user.Id, user.Email!, user.DisplayName, workspaces);
    }

    private async Task<UserRecord?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        if (!AccountWriter.IsStorable(email, AccountLimits.EmailMaxLength))
        {
            return null;
        }

        string normalized = this._userManager.NormalizeEmail(email);

        return await this._context.Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, cancellationToken);
    }

    private async Task<bool> ClearFailuresAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int cleared = await this._context.Users
            .Where(x => x.Id == userId && x.IsActive && (x.LockoutEnd == null || x.LockoutEnd <= now))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.AccessFailedCount, 0)
                    .SetProperty(x => x.LockoutEnd, (DateTimeOffset?)null),
                cancellationToken
            );

        return cleared == 1;
    }

    // One UPDATE: UserManager.AccessFailedAsync loses counts when guesses arrive in parallel.
    private Task<int> CountFailureAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int maximum = this._lockout.MaxFailedAccessAttempts;
        DateTimeOffset? lockoutEnd = now.AddMinutes(this._lockout.LockoutMinutes);

        return this._context.Users
            .Where(x => x.Id == userId && x.LockoutEnabled && (x.LockoutEnd == null || x.LockoutEnd <= now))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LockoutEnd, x => x.AccessFailedCount + 1 >= maximum ? lockoutEnd : x.LockoutEnd)
                    .SetProperty(x => x.AccessFailedCount, x => x.AccessFailedCount + 1 >= maximum ? 0 : x.AccessFailedCount + 1),
                cancellationToken
            );
    }

    // Used up at the limit, after which the account's own lock applies to this browser too.
    private Task<Guid?> FindDeviceAsync(string key, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        byte[] hash = SessionKeys.Hash(key);

        return this._context.KnownDevices
            .Where(x => x.KeyHash == hash && x.UserId == userId && x.ExpiresAt > now)
            .Where(x => x.FailedPasswordChecks < this._lockout.MaxFailedAccessAttempts)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> ClearDeviceFailuresAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        int cleared = await this._context.KnownDevices
            .Where(x => x.Id == deviceId && x.FailedPasswordChecks < this._lockout.MaxFailedAccessAttempts)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.FailedPasswordChecks, 0), cancellationToken);

        return cleared == 1;
    }

    private Task<bool> DeviceExistsAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        return this._context.KnownDevices.AnyAsync(x => x.Id == deviceId, cancellationToken);
    }

    private async Task<bool> CountDeviceFailureAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        int counted = await this._context.KnownDevices
            .Where(x => x.Id == deviceId && x.FailedPasswordChecks < this._lockout.MaxFailedAccessAttempts)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.FailedPasswordChecks, x => x.FailedPasswordChecks + 1),
                cancellationToken
            );

        return counted == 1;
    }

    private Task<int> RehashAsync(UserRecord user, string password, CancellationToken cancellationToken)
    {
        string hash = this._userManager.PasswordHasher.HashPassword(user, password);

        return this._context.Users
            .Where(x => x.Id == user.Id && x.PasswordHash == user.PasswordHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.PasswordHash, hash), cancellationToken);
    }

    private void AddFailure(string action, Guid? userId, Guid? actorUserId, string reason, ClientInfo? client)
    {
        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Failure)
        {
            ActorUserId = actorUserId,
            ResourceType = UserResource,
            ResourceId = userId,
            Metadata = new Dictionary<string, string> { [ReasonKey] = reason },
            Client = client,
        });
    }
}
