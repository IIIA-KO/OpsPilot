using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

// Internal because CreateAsync writes no audit row: each caller adds it in the same transaction.
internal sealed class AccountWriter
{
    private readonly OpsPilotDbContext _context;
    private readonly UserManager<UserRecord> _userManager;
    private readonly ISessionStore _sessions;
    private readonly IAuditWriter _audit;
    private readonly TimeProvider _timeProvider;

    public AccountWriter(
        OpsPilotDbContext context,
        UserManager<UserRecord> userManager,
        ISessionStore sessions,
        IAuditWriter audit,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._userManager = userManager;
        this._sessions = sessions;
        this._audit = audit;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> CreateAsync(
        string email,
        string displayName,
        string password,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();

        email = email.Trim();
        displayName = displayName.Trim();
        if (!IsStorable(email, AccountLimits.EmailMaxLength))
        {
            return AccountErrors.InvalidEmail;
        }

        if (!IsStorable(displayName, AccountLimits.DisplayNameMaxLength))
        {
            return AccountErrors.InvalidDisplayName;
        }

        if (password.Length > AccountLimits.PasswordMaxLength)
        {
            return AccountErrors.InvalidPassword;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var user = new UserRecord
        {
            Id = Guid.CreateVersion7(now),
            Email = email,
            UserName = email,
            DisplayName = displayName,
            IsActive = true,
            ConcurrencyStamp = Guid.NewGuid().ToString(),
            CreatedAt = now,
            UpdatedAt = now,
        };

        try
        {
            IdentityResult result = await this._userManager.CreateAsync(user, password);

            return result.Succeeded
                ? user.Id
                : IdentityErrors.From(result, this._userManager.Options.Password.RequiredLength);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            this._context.ChangeTracker.Clear();

            return AccountErrors.EmailTaken;
        }
    }

    public async Task<Result> DisableAsync(
        Guid userId,
        bool allowOwnerless,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        string stamp = Guid.NewGuid().ToString();

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        // Before the workspaces, so that nobody makes this account an Owner between the check and the commit.
        await this.LockAsync(userId, cancellationToken);
        bool lastOwner = await this.LockAndFindLastOwnershipAsync(userId, cancellationToken);
        if (lastOwner && !allowOwnerless)
        {
            return AccountErrors.LastOwner;
        }

        int disabled = await this._context.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.IsActive, false)
                .SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.ConcurrencyStamp, stamp),
            cancellationToken
        );
        if (disabled == 0)
        {
            return AccountErrors.NotFound;
        }

        await this._sessions.DeleteAllAsync(userId, cancellationToken);
        await KnownDevices.DeleteAllAsync(this._context, userId, cancellationToken);
        await this.DeleteInvitationsAsync(userId, cancellationToken);
        this.AddAudit("Account.Disabled", userId);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Success();
    }

    // Whoever used the account until now may still have a link that it created.
    private Task<int> DeleteInvitationsAsync(Guid userId, CancellationToken cancellationToken) =>
        this._context.Invitations.Where(x => x.InvitedByUserId == userId).ExecuteDeleteAsync(cancellationToken);

    public async Task<Result> EnableAsync(Guid userId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        string stamp = Guid.NewGuid().ToString();

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        int enabled = await this._context.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.IsActive, true)
                .SetProperty(x => x.AccessFailedCount, 0)
                .SetProperty(x => x.LockoutEnd, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now)
                .SetProperty(x => x.ConcurrencyStamp, stamp),
            cancellationToken
        );
        if (enabled == 0)
        {
            return AccountErrors.NotFound;
        }

        this.AddAudit("Account.Enabled", userId);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Success();
    }

    public async Task<Result> ResetPasswordAsync(
        Guid userId,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(newPassword);

        if (newPassword.Length > AccountLimits.PasswordMaxLength)
        {
            return AccountErrors.InvalidPassword;
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        // User before sessions, the order that changing a password and disabling use.
        UserRecord? user = (await this._context.Users
            .FromSql($"SELECT * FROM users WHERE id = {userId} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (user is null)
        {
            return AccountErrors.NotFound;
        }

        user.UpdatedAt = this._timeProvider.GetUtcNow();
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        IdentityResult result = await this._userManager.RemovePasswordAsync(user);
        if (result.Succeeded)
        {
            result = await this._userManager.AddPasswordAsync(user, newPassword);
        }

        if (!result.Succeeded)
        {
            this._context.ChangeTracker.Clear();

            return IdentityErrors.From(result, this._userManager.Options.Password.RequiredLength);
        }

        await this._sessions.DeleteAllAsync(userId, cancellationToken);
        await KnownDevices.DeleteAllAsync(this._context, userId, cancellationToken);
        await this.DeleteInvitationsAsync(userId, cancellationToken);
        this.AddAudit("Account.PasswordReset", userId);
        await this._context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new Success();
    }

    public Task<int> LockAsync(Guid userId, CancellationToken cancellationToken) =>
        this._context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM users WHERE id = {userId} FOR NO KEY UPDATE",
            cancellationToken
        );

    private void AddAudit(string action, Guid userId)
    {
        this._audit.Add(new AuditEntry(AuditActorType.System, action, AuditOutcome.Success)
        {
            ResourceType = "User",
            ResourceId = userId,
        });
    }

    // The workspace locks make two disables of its last two Owners run one after the other, so the second sees the first.
    private async Task<bool> LockAndFindLastOwnershipAsync(Guid userId, CancellationToken cancellationToken)
    {
        List<Guid> owned = await this._context.Database
            .SqlQuery<Guid>(
                $"""
                SELECT w.id AS "Value" FROM workspaces w
                WHERE w.is_active AND EXISTS (
                    SELECT 1 FROM workspace_memberships m JOIN users u ON u.id = m.user_id
                    WHERE m.workspace_id = w.id AND m.user_id = {userId} AND m.role = 'Owner' AND u.is_active)
                ORDER BY w.id
                FOR NO KEY UPDATE OF w
                """
            )
            .ToListAsync(cancellationToken);

        return await this._context.Workspaces
            .Where(workspace => owned.Contains(workspace.Id))
            .AnyAsync(
                workspace => !this._context.Memberships.Any(membership =>
                    membership.WorkspaceId == workspace.Id
                    && membership.UserId != userId
                    && membership.Role == WorkspaceRole.Owner
                    && this._context.Users.Any(user => user.Id == membership.UserId && user.IsActive)),
                cancellationToken
            );
    }

    public static bool IsStorable(string value, int maximumLength) =>
        value.Length > 0 && value.Length <= maximumLength && !value.Any(char.IsControl) && IsWellFormed(value);

    private static bool IsWellFormed(string value) =>
        value.EnumerateRunes().All(x => x != Rune.ReplacementChar);
}
