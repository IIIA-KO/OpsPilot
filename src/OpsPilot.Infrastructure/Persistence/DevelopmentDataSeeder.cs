using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

public sealed record SeedMembership(Guid UserId, Guid WorkspaceId, WorkspaceRole Role);

public sealed class DevelopmentDataSeeder
{
    private readonly IServiceProvider _services;
    private readonly TimeProvider _timeProvider;

    public DevelopmentDataSeeder(IServiceProvider services, TimeProvider timeProvider)
    {
        this._services = services;
        this._timeProvider = timeProvider;
    }

    public async Task SeedAsync(
        IReadOnlyCollection<Guid> configuredUserIds,
        IReadOnlyCollection<SeedMembership> memberships,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(configuredUserIds);
        ArgumentNullException.ThrowIfNull(memberships);

        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        OpsPilotDbContext context = scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();

        Guid[] userIds = [.. configuredUserIds.Concat(memberships.Select(x => x.UserId)).Distinct()];
        Guid[] workspaceIds = [.. memberships.Select(x => x.WorkspaceId).Distinct()];
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        List<UserRecord> users = await context.Users
            .Where(x => userIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        foreach (UserRecord user in users)
        {
            string email = Email(user.Id);
            if (!user.IsActive || user.Email != email)
            {
                user.IsActive = true;
                user.Email = email;
                user.UpdatedAt = now;
            }
        }

        context.Users.AddRange(userIds.Except(users.Select(x => x.Id)).Select(id => new UserRecord
        {
            Id = id,
            Email = Email(id),
            DisplayName = "Development user",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        }));

        List<WorkspaceRecord> workspaces = await context.Workspaces
            .Where(x => workspaceIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        foreach (WorkspaceRecord workspace in workspaces.Where(x => !x.IsActive))
        {
            workspace.IsActive = true;
            workspace.UpdatedAt = now;
        }

        context.Workspaces.AddRange(workspaceIds.Except(workspaces.Select(x => x.Id)).Select(id => new WorkspaceRecord
        {
            Id = id,
            Name = "Development workspace",
            Slug = id.ToString("N"),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        }));

        Dictionary<(Guid UserId, Guid WorkspaceId), WorkspaceRole> wanted = [];
        foreach (SeedMembership membership in memberships)
        {
            wanted[(membership.UserId, membership.WorkspaceId)] = membership.Role;
        }

        List<MembershipRecord> existing = await context.Memberships
            .Where(x => userIds.Contains(x.UserId))
            .ToListAsync(cancellationToken);
        foreach (MembershipRecord record in existing)
        {
            if (wanted.Remove((record.UserId, record.WorkspaceId), out WorkspaceRole role))
            {
                record.Role = role;
            }
            else
            {
                context.Memberships.Remove(record);
            }
        }

        context.Memberships.AddRange(wanted.Select(x => new MembershipRecord
        {
            Id = Guid.CreateVersion7(now),
            UserId = x.Key.UserId,
            WorkspaceId = x.Key.WorkspaceId,
            Role = x.Value,
            CreatedAt = now,
        }));

        await context.SaveChangesAsync(cancellationToken);
    }

    private static string Email(Guid userId) => $"{userId}@development.invalid";
}
