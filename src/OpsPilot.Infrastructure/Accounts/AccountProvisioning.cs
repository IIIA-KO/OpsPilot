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

internal sealed class AccountProvisioning : IAccountProvisioning
{
    private const string SlugIndex = "ix_workspaces_slug";

    private readonly OpsPilotDbContext _context;
    private readonly AccountWriter _accounts;
    private readonly IAuditWriter _audit;
    private readonly ILookupNormalizer _normalizer;
    private readonly TimeProvider _timeProvider;

    public AccountProvisioning(
        OpsPilotDbContext context,
        AccountWriter accounts,
        IAuditWriter audit,
        ILookupNormalizer normalizer,
        TimeProvider timeProvider
    )
    {
        this._context = context;
        this._accounts = accounts;
        this._audit = audit;
        this._normalizer = normalizer;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<ProvisionedAccount>> CreateOwnerAsync(
        NewOwner owner,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(owner);

        string name = owner.WorkspaceName.Trim();
        if (name.Length == 0 || name.Length > WorkspaceLimits.NameMaxLength || name.Any(char.IsControl))
        {
            return WorkspaceErrors.InvalidName;
        }

        string slug = owner.WorkspaceSlug ?? WorkspaceSlug.FromName(name);
        if (!WorkspaceSlug.IsValid(slug))
        {
            return WorkspaceErrors.InvalidSlug;
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Result<Guid> created = await this._accounts.CreateAsync(
            owner.Email,
            owner.DisplayName,
            owner.Password,
            cancellationToken
        );
        if (created is not Guid userId)
        {
            return (Error)created.Value!;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var workspace = new WorkspaceRecord
        {
            Id = Guid.CreateVersion7(now),
            Name = name,
            Slug = slug,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        this._context.Workspaces.Add(workspace);
        this.AddAudit("Workspace.Created", "Workspace", workspace.Id, workspace.Id);

        return await this.JoinAsync(transaction, userId, workspace.Id, slug, WorkspaceRole.Owner, cancellationToken);
    }

    public async Task<Result<ProvisionedAccount>> AddUserAsync(
        NewMember member,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(member);

        if (!Enum.IsDefined(member.Role))
        {
            throw new ArgumentException("The role is not a workspace role.", nameof(member));
        }

        if (!WorkspaceSlug.IsValid(member.WorkspaceSlug))
        {
            return WorkspaceErrors.NotFound;
        }

        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);
        Guid? workspaceId = await this._context.Workspaces
            .Where(x => x.Slug == member.WorkspaceSlug && x.IsActive)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (workspaceId is not { } id)
        {
            return WorkspaceErrors.NotFound;
        }

        Result<Guid> created = await this._accounts.CreateAsync(
            member.Email,
            member.DisplayName,
            member.Password,
            cancellationToken
        );
        if (created is not Guid userId)
        {
            return (Error)created.Value!;
        }

        return await this.JoinAsync(transaction, userId, id, member.WorkspaceSlug, member.Role, cancellationToken);
    }

    public async Task<Result> DisableAsync(string email, bool allowOwnerless, CancellationToken cancellationToken) =>
        await this.FindIdAsync(email, cancellationToken) is { } userId
            ? await this._accounts.DisableAsync(userId, allowOwnerless, cancellationToken)
            : AccountErrors.NotFound;

    public async Task<Result> EnableAsync(string email, CancellationToken cancellationToken) =>
        await this.FindIdAsync(email, cancellationToken) is { } userId
            ? await this._accounts.EnableAsync(userId, cancellationToken)
            : AccountErrors.NotFound;

    public async Task<Result> ResetPasswordAsync(
        string email,
        string newPassword,
        CancellationToken cancellationToken
    ) =>
        await this.FindIdAsync(email, cancellationToken) is { } userId
            ? await this._accounts.ResetPasswordAsync(userId, newPassword, cancellationToken)
            : AccountErrors.NotFound;

    private async Task<Guid?> FindIdAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);

        string address = email.Trim();
        if (address.Any(char.IsControl))
        {
            return null;
        }

        string normalized = this._normalizer.NormalizeEmail(address)!;

        return await this._context.Users
            .Where(x => x.NormalizedEmail == normalized)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<Result<ProvisionedAccount>> JoinAsync(
        IDbContextTransaction transaction,
        Guid userId,
        Guid workspaceId,
        string slug,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        var membership = new MembershipRecord
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            WorkspaceId = workspaceId,
            Role = role,
            CreatedAt = now,
        };
        this._context.Memberships.Add(membership);
        this.AddAudit("Account.Created", "User", userId, null);
        this.AddAudit(
            "WorkspaceMembership.Created",
            "WorkspaceMembership",
            membership.Id,
            workspaceId,
            new Dictionary<string, string> { ["userId"] = userId.ToString(), ["role"] = role.ToString() }
        );

        try
        {
            await this._context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { ConstraintName: SlugIndex })
        {
            this._context.ChangeTracker.Clear();

            return WorkspaceErrors.SlugTaken;
        }

        await transaction.CommitAsync(cancellationToken);

        return new ProvisionedAccount(userId, workspaceId, slug);
    }

    private void AddAudit(
        string action,
        string resourceType,
        Guid resourceId,
        Guid? workspaceId,
        IReadOnlyDictionary<string, string>? metadata = null
    )
    {
        this._audit.Add(new AuditEntry(AuditActorType.System, action, AuditOutcome.Success)
        {
            WorkspaceId = workspaceId,
            ResourceType = resourceType,
            ResourceId = resourceId,
            Metadata = metadata,
        });
    }
}
