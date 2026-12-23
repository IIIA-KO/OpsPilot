using System.Text.Json;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Infrastructure.Persistence.Configurations;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Accounts;

internal sealed class AuditWriter : IAuditWriter
{
    private readonly OpsPilotDbContext _context;
    private readonly TimeProvider _timeProvider;

    public AuditWriter(OpsPilotDbContext context, TimeProvider timeProvider)
    {
        this._context = context;
        this._timeProvider = timeProvider;
    }

    public void Add(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        this._context.AuditEvents.Add(new AuditEventRecord
        {
            Id = Guid.CreateVersion7(now),
            WorkspaceId = entry.WorkspaceId,
            ActorUserId = entry.ActorUserId,
            ActorType = entry.ActorType,
            Action = StorableText.Cut(entry.Action, AuditEventConfiguration.ActionMaxLength),
            ResourceType = Cut(entry.ResourceType, AuditEventConfiguration.ResourceTypeMaxLength),
            ResourceId = entry.ResourceId,
            Outcome = entry.Outcome,
            Metadata = entry.Metadata is null ? null : JsonSerializer.Serialize(entry.Metadata),
            IpAddress = entry.Client?.IpAddress,
            UserAgent = Cut(entry.Client?.UserAgent, AuditEventConfiguration.UserAgentMaxLength),
            CreatedAt = now,
        });
    }

    private static string? Cut(string? value, int maximumLength) =>
        value is null ? null : StorableText.Cut(value, maximumLength);
}
