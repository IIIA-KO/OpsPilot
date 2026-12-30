using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class DemoCleanupTests
{
    private static readonly string[] Tables =
    [
        "investigations", "investigation_integrations", "evidence", "evidence_collections", "evidence_requests",
        "analysis_requests", "analysis_runs", "investigation_results", "rca_documents", "background_jobs",
        "idempotency_records",
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Cleanup_ShouldDeleteNothing_WhenTheDatabaseIsNotOnlyADemo(bool hasOperator, bool hasOtherWorkspace)
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(cancellationToken: Token);
        (Guid demo, Guid user) = await SeedDemoAsync(database, hasOperator);
        Guid old = await SeedAsync(database, demo, user, TimeSpan.FromHours(25), "Completed");
        if (hasOtherWorkspace)
        {
            await ExecuteAsync(database, $"""
                INSERT INTO workspaces (id, name, slug, is_active, created_at, updated_at)
                VALUES ('{Guid.CreateVersion7()}', 'Other', 'other', true, now(), now())
                """);
        }

        int removed = await CleanUpAsync(database);

        Assert.Equal(0, removed);
        Assert.Equal(1L, await CountAsync(database, $"SELECT count(*) FROM investigations WHERE id = '{old}'"));
    }

    [Fact]
    public async Task Cleanup_ShouldDeleteOldFinishedDemoInvestigationsWithEverythingUnderThem()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(cancellationToken: Token);
        (Guid demo, Guid user) = await SeedDemoAsync(database, hasOperator: true);
        Guid old = await SeedAsync(database, demo, user, TimeSpan.FromHours(25), "Completed");
        Guid recent = await SeedAsync(database, demo, user, TimeSpan.FromHours(1), "Completed");
        Guid active = await SeedAsync(database, demo, user, TimeSpan.FromHours(25), "Processing");

        int removed = await CleanUpAsync(database);

        Assert.Equal(1, removed);
        foreach (string table in Tables)
        {
            string column = table switch
            {
                "investigations" => "id",
                "idempotency_records" => "resource_id",
                _ => "investigation_id",
            };
            Assert.Equal((table, 0L), (table, await CountAsync(database, $"SELECT count(*) FROM {table} WHERE {column} = '{old}'")));
            foreach (Guid kept in new[] { recent, active })
            {
                Assert.Equal((table, 1L), (table, await CountAsync(database, $"SELECT count(*) FROM {table} WHERE {column} = '{kept}'")));
            }
        }
    }

    private static async Task<(Guid Workspace, Guid User)> SeedDemoAsync(PostgresDatabase database, bool hasOperator)
    {
        var workspace = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        await TestAccounts.SeedAsync(
            database.ConnectionString,
            [],
            [new SeedMembership(user, workspace, WorkspaceRole.Owner)],
            Token
        );
        await ExecuteAsync(database, $"UPDATE workspaces SET slug = 'opspilot-demo' WHERE id = '{workspace}'");
        if (hasOperator)
        {
            await ExecuteAsync(database, $"""
                UPDATE users
                SET email = '{DemoIdentity.OperatorEmail}', normalized_email = upper('{DemoIdentity.OperatorEmail}')
                WHERE id = '{user}'
                """);
        }

        return (workspace, user);
    }

    private static async Task<int> CleanUpAsync(PostgresDatabase database)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLogging()
            .AddPersistence()
            .AddDemo()
            .Configure<PersistenceOptions>(options => options.ConnectionString = database.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IDemoStore>()
            .RemoveInvestigationsAsync(DateTimeOffset.UtcNow.AddHours(-24), Token);
    }

    private static async Task<Guid> SeedAsync(
        PostgresDatabase database,
        Guid workspace,
        Guid user,
        TimeSpan age,
        string jobStatus
    )
    {
        var id = Guid.CreateVersion7();
        var integration = Guid.CreateVersion7();
        var request = Guid.CreateVersion7();
        var provider = Guid.CreateVersion7();
        var job = Guid.CreateVersion7();
        string created = $"now() - interval '{(int)age.TotalMinutes} minutes'";
        string lease = jobStatus == "Processing" ? "'worker', now() + interval '1 hour'" : "NULL, NULL";
        await ExecuteAsync(database, $$"""
            INSERT INTO integrations (id, workspace_id, name, provider_type, base_url, status, configuration, created_at, updated_at)
            VALUES ('{{integration}}', '{{workspace}}', '{{integration}}', 'Prometheus', 'http://prometheus:9090', 'Pending',
                '{"timeoutSeconds": 30, "serviceLabel": "service"}', now(), now());
            INSERT INTO ai_providers (id, workspace_id, name, kind, base_url, model, timeout_seconds, maximum_input_tokens,
                maximum_output_tokens, created_at, updated_at)
            VALUES ('{{provider}}', '{{workspace}}', '{{provider}}', 'Anthropic', 'https://ai.test.invalid', 'm', 60, 1000, 1000, now(), now());
            INSERT INTO investigations (id, workspace_id, created_by_user_id, title, status, created_at, updated_at,
                incident_started_at, incident_ended_at)
            VALUES ('{{id}}', '{{workspace}}', '{{user}}', 't', 'Completed', {{created}}, now(), now() - interval '1 hour', now());
            INSERT INTO investigation_integrations (workspace_id, investigation_id, integration_id)
            VALUES ('{{workspace}}', '{{id}}', '{{integration}}');
            INSERT INTO evidence_requests (id, workspace_id, investigation_id, job_id, round, position, signal, outcome,
                item_count, withheld_count, is_truncated, reason, created_at)
            VALUES ('{{request}}', '{{workspace}}', '{{id}}', '{{job}}', 1, 1, 's', 'Collected', 0, 0, false, 'r', now());
            INSERT INTO evidence (id, workspace_id, investigation_id, source_integration_id, evidence_type, signal, source,
                content, content_hash, collected_at, created_at, evidence_request_id)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{id}}', '{{integration}}', 'Metric', 'ErrorRate', 's', '{}', 'h', now(), now(), '{{request}}');
            INSERT INTO evidence_collections (workspace_id, investigation_id, integration_id, signal, source, job_id, outcome,
                item_count, withheld_count, is_truncated, collected_at)
            VALUES ('{{workspace}}', '{{id}}', '{{integration}}', 'ErrorRate', 's', '{{job}}', 'Collected', 1, 0, false, now());
            INSERT INTO analysis_requests (id, workspace_id, investigation_id, job_id, purpose, provider, model, prompt_version,
                ai_provider_id, ai_provider_name, context, evidence_ids, created_at)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{id}}', '{{job}}', 'Analysis', 'p', 'm', '1', '{{provider}}', 'n', 'c', '{}', now());
            INSERT INTO analysis_runs (id, workspace_id, investigation_id, job_id, ai_provider_id, ai_provider_name,
                requested_by_user_id, status, created_at)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{id}}', '{{job}}', '{{provider}}', 'n', '{{user}}', 'Pending', now());
            INSERT INTO investigation_results (id, workspace_id, investigation_id, version, provider, model, prompt_version,
                ai_provider_id, ai_provider_name, schema_version, content, duration_ms, included_evidence_count,
                total_evidence_count, created_at)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{id}}', 1, 'p', 'm', '1', '{{provider}}', 'n', '1', '{}', 1, 1, 1, now());
            INSERT INTO rca_documents (id, workspace_id, investigation_id, result_version, status, revision, created_by_user_id,
                updated_by_user_id, created_at, updated_at, problem, resources, cause_chain, impact, actions, remediations,
                investigation, open_questions)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{id}}', 1, 'Draft', 1, '{{user}}', '{{user}}', now(), now(),
                '', '', '', '', '', '', '', '');
            INSERT INTO background_jobs (id, workspace_id, investigation_id, initiated_by_user_id, job_type, status, attempts,
                max_attempts, available_at, locked_by, locked_until, created_at, updated_at)
            VALUES ('{{job}}', '{{workspace}}', '{{id}}', '{{user}}', 'RunInvestigation', '{{jobStatus}}', 1, 3, now(), {{lease}}, now(), now());
            INSERT INTO idempotency_records (id, workspace_id, user_id, operation_name, idempotency_key, request_hash,
                resource_id, created_at, expires_at)
            VALUES (gen_random_uuid(), '{{workspace}}', '{{user}}', 'CreateInvestigation', '{{id}}', 'h', '{{id}}', now(), now() + interval '1 day')
            """);

        return id;
    }

    private static async Task ExecuteAsync(PostgresDatabase database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<long> CountAsync(PostgresDatabase database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        return (long)(await command.ExecuteScalarAsync(Token))!;
    }
}
