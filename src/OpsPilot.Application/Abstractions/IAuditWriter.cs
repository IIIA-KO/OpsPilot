using System.Net;

namespace OpsPilot.Application.Abstractions;

public enum AuditActorType
{
    User = 0,
    System = 1,
    Worker = 2,
}

public enum AuditOutcome
{
    Success = 0,
    Failure = 1,
    Denied = 2,
}

public sealed record ClientInfo(IPAddress? IpAddress, string? UserAgent);

public sealed record AuditEntry(AuditActorType ActorType, string Action, AuditOutcome Outcome)
{
    public Guid? WorkspaceId { get; init; }

    public Guid? ActorUserId { get; init; }

    public string? ResourceType { get; init; }

    public Guid? ResourceId { get; init; }

    public IReadOnlyDictionary<string, string>? Metadata { get; init; }

    public ClientInfo? Client { get; init; }
}

public interface IAuditWriter
{
    void Add(AuditEntry entry);
}
