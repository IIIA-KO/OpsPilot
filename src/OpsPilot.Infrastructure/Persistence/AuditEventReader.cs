using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class AuditEventReader : IAuditEventReader
{
    private const string SubjectKey = "userId";

    private readonly OpsPilotDbContext _context;

    public AuditEventReader(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public async Task<PagedResult<AuditEventDetails>> ListAsync(
        Guid workspaceId,
        AuditEventFilter filter,
        PageRequest page,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        IQueryable<AuditEventRecord> query =
            this._context.AuditEvents.AsNoTracking().Where(x => x.WorkspaceId == workspaceId);
        if (filter.ResourceTypes.Count > 0)
        {
            query = query.Where(x => filter.ResourceTypes.Contains(x.ResourceType!));
        }

        if (filter.PersonId is { } personId)
        {
            string subject = JsonSerializer.Serialize(new Dictionary<string, string> { [SubjectKey] = personId.ToString() });
            query = query.Where(x => x.ActorUserId == personId || EF.Functions.JsonContains(x.Metadata!, subject));
        }

        if (filter.From is { } from)
        {
            DateTimeOffset start = from.ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= start);
        }

        if (filter.To is { } to)
        {
            DateTimeOffset end = to.ToUniversalTime();
            query = query.Where(x => x.CreatedAt <= end);
        }

        int totalCount = await query.CountAsync(cancellationToken);
        List<AuditEventRecord> events = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip(page.Skip(totalCount))
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        List<(AuditEventRecord Record, Dictionary<string, string> Metadata)> read =
            [.. events.Select(x => (x, ReadMetadata(x.Metadata)))];
        Dictionary<Guid, string> names = await this.NamesAsync(workspaceId, read, cancellationToken);

        return new PagedResult<AuditEventDetails>(
            [.. read.Select(x => Details(x.Record, x.Metadata, names))],
            page.Page,
            page.PageSize,
            totalCount
        );
    }

    private static AuditEventDetails Details(
        AuditEventRecord record,
        Dictionary<string, string> metadata,
        Dictionary<Guid, string> names
    )
    {
        Guid? named = Subject(metadata) ?? record.ResourceId;

        return new AuditEventDetails(
            record.Id,
            record.Action,
            record.Outcome,
            record.ActorType,
            record.ActorUserId,
            record.ActorUserId is { } actor ? names.GetValueOrDefault(actor) : null,
            record.ResourceType,
            record.ResourceId,
            named is { } id ? names.GetValueOrDefault(id) : null,
            metadata,
            record.CreatedAt
        );
    }

    // A removed membership has no row any more, so its events name the person in the metadata.
    private static Guid? Subject(Dictionary<string, string> metadata) =>
        metadata.TryGetValue(SubjectKey, out string? value) && Guid.TryParse(value, out Guid id) ? id : null;

    private static Dictionary<string, string> ReadMetadata(string? metadata) =>
        metadata is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(metadata) ?? [];

    private async Task<Dictionary<Guid, string>> NamesAsync(
        Guid workspaceId,
        List<(AuditEventRecord Record, Dictionary<string, string> Metadata)> events,
        CancellationToken cancellationToken
    )
    {
        HashSet<Guid> people =
            [.. events.Select(x => x.Record.ActorUserId).Concat(events.Select(x => Subject(x.Metadata))).OfType<Guid>()];
        HashSet<Guid> resources = [.. events.Select(x => x.Record.ResourceId).OfType<Guid>()];

        Dictionary<Guid, string> names = [];
        await AddAsync(this._context.Users
            .Where(x => people.Contains(x.Id))
            .Select(x => new KeyValuePair<Guid, string>(x.Id, x.DisplayName)));
        await AddAsync(this._context.Investigations
            .Where(x => x.WorkspaceId == workspaceId && resources.Contains(x.Id))
            .Select(x => new KeyValuePair<Guid, string>(x.Id, x.Title)));
        await AddAsync(this._context.Integrations
            .Where(x => x.WorkspaceId == workspaceId && resources.Contains(x.Id))
            .Select(x => new KeyValuePair<Guid, string>(x.Id, x.Name)));
        await AddAsync(this._context.AIProviders
            .Where(x => x.WorkspaceId == workspaceId && resources.Contains(x.Id))
            .Select(x => new KeyValuePair<Guid, string>(x.Id, x.Name)));
        await AddAsync(
            from document in this._context.RcaDocuments
            join investigation in this._context.Investigations on document.InvestigationId equals investigation.Id
            where document.WorkspaceId == workspaceId && resources.Contains(document.Id)
            select new KeyValuePair<Guid, string>(document.Id, investigation.Title));

        return names;

        async Task AddAsync(IQueryable<KeyValuePair<Guid, string>> source)
        {
            foreach ((Guid id, string name) in await source.ToListAsync(cancellationToken))
            {
                names[id] = name;
            }
        }
    }
}
