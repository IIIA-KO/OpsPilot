namespace OpsPilot.Application.Abstractions;

public sealed record AuditEventFilter(
    IReadOnlyList<string> ResourceTypes,
    Guid? PersonId,
    DateTimeOffset? From,
    DateTimeOffset? To
);

public sealed record AuditEventDetails(
    Guid Id,
    string Action,
    AuditOutcome Outcome,
    AuditActorType ActorType,
    Guid? ActorUserId,
    string? ActorName,
    string? ResourceType,
    Guid? ResourceId,
    string? ResourceName,
    IReadOnlyDictionary<string, string> Metadata,
    DateTimeOffset CreatedAt
);

public interface IAuditEventReader
{
    // Only events of this workspace. Sign-ins and other events of an account belong to no workspace.
    Task<PagedResult<AuditEventDetails>> ListAsync(
        Guid workspaceId,
        AuditEventFilter filter,
        PageRequest page,
        CancellationToken cancellationToken
    );
}
