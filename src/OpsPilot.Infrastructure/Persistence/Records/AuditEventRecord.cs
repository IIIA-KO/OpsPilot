using System.Net;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class AuditEventRecord
{
    public Guid Id { get; set; }

    public Guid? WorkspaceId { get; set; }

    public Guid? ActorUserId { get; set; }

    public AuditActorType ActorType { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? ResourceType { get; set; }

    public Guid? ResourceId { get; set; }

    public AuditOutcome Outcome { get; set; }

    public string? Metadata { get; set; }

    public IPAddress? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
