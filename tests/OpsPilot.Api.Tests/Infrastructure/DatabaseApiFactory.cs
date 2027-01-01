using Npgsql;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Infrastructure;

public class DatabaseApiFactory : ApiFactory, IAsyncLifetime
{
    private PostgresDatabase? _database;

    protected override string ConnectionString =>
        this._database?.ConnectionString ?? throw new InvalidOperationException("The database is not created yet.");

    protected override string ApplicationConnectionString =>
        this._database?.ApplicationConnectionString ?? throw new InvalidOperationException("The database is not created yet.");

    public virtual async ValueTask InitializeAsync()
    {
        this._database = await PostgresDatabase.CreateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (this._database is not null)
        {
            await this._database.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(this.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        return connection;
    }

    public async Task<int> ExecuteAsync(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(this.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = Command(connection, sql, parameters);

        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task<T> ScalarAsync<T>(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(this.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = Command(connection, sql, parameters);

        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public Task StartAsync(Guid investigationId) =>
        this.ExecuteAsync(
            "UPDATE investigations SET status = 'CollectingEvidence', started_at = now() WHERE id = $1",
            investigationId
        );

    public async Task CompleteAsync(Guid investigationId)
    {
        await this.ExecuteAsync(
            "UPDATE investigations SET status = 'Completed', completed_at = now() WHERE id = $1",
            investigationId
        );
        await this.ExecuteAsync("UPDATE background_jobs SET status = 'Completed' WHERE investigation_id = $1", investigationId);
    }

    public async Task AnalyzeAsync(Guid workspaceId, Guid investigationId, Guid integrationId)
    {
        await this.CompleteAsync(investigationId);
        var evidenceId = Guid.CreateVersion7();
        string report = StubAIProvider.Report(evidenceId.ToString()).TrimEnd()[..^1]
            + $$$""","evidenceNames":{"E1":"{{{evidenceId}}}"}}""";
        await this.ExecuteAsync(
            """
            INSERT INTO investigation_results (id, workspace_id, investigation_id, version, provider, model, prompt_version, schema_version,
                content, input_tokens, output_tokens, duration_ms, created_at)
            VALUES (gen_random_uuid(), $1, $2, 1, 'Stub', 'stub-model', 'v1', '1.0', $3::jsonb, 100, 20, 5, now())
            """,
            workspaceId,
            investigationId,
            report
        );
        await this.ExecuteAsync(
            """
            INSERT INTO evidence (id, workspace_id, investigation_id, source_integration_id, evidence_type, signal, source, summary,
                content, content_hash, event_timestamp, collected_at, created_at)
            VALUES ($1, $2, $3, $4, 'Log', 'ErrorLogs', 'Loki', 'Error from api: no free connection',
                '{"timestamp":"2026-12-20T14:05:00Z","severity":"Error","service":"api","message":"no free connection","isMessageCut":false,"attributes":{}}',
                'hash', '2026-12-20T14:05:00Z', now(), now())
            """,
            evidenceId,
            workspaceId,
            investigationId,
            integrationId
        );
    }

    public async Task FailAsync(Guid investigationId)
    {
        await this.ExecuteAsync(
            """
            UPDATE investigations
            SET status = 'Failed', failure_code = 'Investigations.ProcessingFailed',
                failure_message = 'The investigation could not be processed.'
            WHERE id = $1
            """,
            investigationId
        );
        await this.ExecuteAsync("UPDATE background_jobs SET status = 'Failed' WHERE investigation_id = $1", investigationId);
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object[] parameters)
    {
        NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (object parameter in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = parameter });
        }

        return command;
    }
}
