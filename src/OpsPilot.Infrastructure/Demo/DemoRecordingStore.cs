using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Demo;

internal sealed class DemoRecordingStore : IDemoRecordingStore
{
    // In foreign key order. Accounts, credentials, jobs and audit events are never part of a recording.
    private static readonly (string Name, string Key, string Order)[] Tables =
    [
        ("investigations", "id", "id"),
        ("investigation_integrations", "investigation_id", "integration_id"),
        ("evidence_collections", "investigation_id", "integration_id, signal"),
        ("evidence", "investigation_id", "event_timestamp, id"),
        ("analysis_requests", "investigation_id", "created_at, id"),
        ("investigation_results", "investigation_id", "version"),
        ("rca_documents", "investigation_id", "id"),
    ];

    private readonly OpsPilotDbContext _context;
    private readonly IDemoStore _store;
    private readonly DemoRecordings _recordings;

    public DemoRecordingStore(OpsPilotDbContext context, IDemoStore store, DemoRecordings recordings)
    {
        this._context = context;
        this._store = store;
        this._recordings = recordings;
    }

    public async Task<Result<string>> ExportAsync(DemoIncident incident, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(incident);

        if (await this.FindNamesAsync(cancellationToken) is not { } names)
        {
            return DemoErrors.NotPrepared;
        }

        Guid workspaceId = names[DemoPlaceholders.Workspace];
        Guid? newest = await this._context.Investigations
            .Where(x => x.WorkspaceId == workspaceId
                && x.Description == incident.Symptoms
                && x.Status == InvestigationStatus.Completed)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (newest is not { } id)
        {
            return DemoErrors.NothingToRecord;
        }

        // Neither belongs to a recording, and a result that refers to them would be incomplete.
        if (await this._context.AnalysisRuns.AnyAsync(x => x.InvestigationId == id, cancellationToken)
            || await this._context.EvidenceRequests.AnyAsync(x => x.InvestigationId == id, cancellationToken))
        {
            return DemoErrors.NothingToRecord;
        }

        var tables = new JsonObject();
        foreach ((string name, string key, string order) in Tables)
        {
            string rows = await this._context.Database
                .SqlQueryRaw<string>(
                    SelectRows(name, key, order),
                    workspaceId,
                    id
                )
                .SingleAsync(cancellationToken);
            tables[name] = JsonNode.Parse(names.Aggregate(rows, (text, x) => text.Replace($"{x.Value}", $"{x.Key}", StringComparison.Ordinal)));
        }

        if (tables["investigation_results"] is not JsonArray { Count: 1 } results
            || tables["rca_documents"] is not JsonArray { Count: 1 })
        {
            return DemoErrors.NothingToRecord;
        }

        if (NamesAnotherAccount(tables))
        {
            return DemoErrors.OtherAccount;
        }

        return DemoRecordingFile.Write(
            incident,
            id,
            results[0]!["model"]!.GetValue<string>(),
            results[0]!["created_at"]!.GetValue<DateTimeOffset>(),
            tables
        );
    }

    public async Task<Result<int>> ImportAsync(CancellationToken cancellationToken)
    {
        if (this._context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The recordings are imported inside a transaction.");
        }

        if (await this.FindNamesAsync(cancellationToken) is not { } names)
        {
            return DemoErrors.NotPrepared;
        }

        // The import replaces every investigation, so it must not meet those that somebody paid for.
        if (await this._context.AIProviders.AnyAsync(cancellationToken)
            || await this._context.Jobs.AnyAsync(cancellationToken)
            || await this._context.AuditEvents.AnyAsync(x => x.Action == "Investigation.Created", cancellationToken))
        {
            return DemoErrors.LiveDatabase;
        }

        Guid workspaceId = names[DemoPlaceholders.Workspace];
        Guid[] old = await this._context.Investigations
            .Where(x => x.WorkspaceId == workspaceId)
            .Select(x => x.Id)
            .ToArrayAsync(cancellationToken);
        await DemoInvestigations.DeleteAsync(this._context, workspaceId, old, cancellationToken);

        foreach (DemoRecordingFile recording in this._recordings.Files)
        {
            JsonNode tables = JsonNode.Parse(
                names.Aggregate(recording.Tables.ToJsonString(), (text, x) => text.Replace($"{x.Key}", $"{x.Value}", StringComparison.Ordinal))
            )!;
            foreach ((string name, _, _) in Tables)
            {
                JsonArray rows = tables[name]!.AsArray();
                if (rows.Count == 0)
                {
                    continue;
                }

                await this._context.Database.ExecuteSqlRawAsync(
                    InsertRows(name, rows[0]!.AsObject().Select(x => x.Key)),
                    [new NpgsqlParameter("rows", NpgsqlDbType.Jsonb) { Value = rows.ToJsonString() }],
                    cancellationToken
                );
            }
        }

        return this._recordings.Files.Count;
    }

    private static bool NamesAnotherAccount(JsonObject tables) =>
        tables
            .SelectMany(table => table.Value!.AsArray())
            .SelectMany(row => row!.AsObject())
            .Any(column => column.Key.EndsWith("_user_id", StringComparison.Ordinal)
                && column.Value is { } account
                && account.GetValue<string>() != $"{DemoPlaceholders.Visitor}");

    // The table names come from Tables and the column names from our own files; every value is a parameter.
    private static string SelectRows(string table, string key, string order) =>
        $$"""
        SELECT coalesce(jsonb_agg(to_jsonb(t) - 'ai_provider_id' ORDER BY {{order}}), '[]')::text AS "Value"
        FROM {{table}} AS t
        WHERE t.workspace_id = {0} AND t.{{key}} = {1}
        """;

    // Names the columns, so that a column added later gets its default and one that is gone is an error.
    private static string InsertRows(string table, IEnumerable<string> keys)
    {
        string columns = string.Join(", ", keys.Select(x => $"\"{x.Replace("\"", "\"\"", StringComparison.Ordinal)}\""));

        return $"INSERT INTO {table} ({columns}) SELECT {columns} FROM jsonb_populate_recordset(null::{table}, @rows)";
    }

    // What differs between two installations, by the fixed value that stands for it in a recording.
    private async Task<Dictionary<Guid, Guid>?> FindNamesAsync(CancellationToken cancellationToken)
    {
        if (await this._store.FindOperatorAsync(cancellationToken) is not { } owner
            || await this._store.FindVisitorAsync(cancellationToken) is not { } visitor)
        {
            return null;
        }

        List<Integration> integrations = await this._context.Integrations
            .AsNoTracking()
            .Where(x => x.WorkspaceId == owner.WorkspaceId)
            .ToListAsync(cancellationToken);

        return integrations.Find(x => x.Name == DemoIdentity.PrometheusIntegration) is { } prometheus
            && integrations.Find(x => x.Name == DemoIdentity.LokiIntegration) is { } loki
                ? new()
                {
                    [DemoPlaceholders.Workspace] = owner.WorkspaceId,
                    [DemoPlaceholders.Visitor] = visitor.UserId,
                    [DemoPlaceholders.Prometheus] = prometheus.Id,
                    [DemoPlaceholders.Loki] = loki.Id,
                }
                : null;
    }
}
