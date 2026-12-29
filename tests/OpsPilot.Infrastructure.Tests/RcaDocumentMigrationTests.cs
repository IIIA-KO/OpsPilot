using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class RcaDocumentMigrationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migration_ShouldKeepTheTextOfExistingDocuments()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(migrate: false, Token);
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = database.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>()
            .GetService<IMigrator>().MigrateAsync("20261229151439_AddRcaDocuments", Token);
        await ScalarAsync(database, """
            INSERT INTO users (id, email, normalized_email, user_name, normalized_user_name, display_name, security_stamp,
                concurrency_stamp, email_confirmed, lockout_enabled, access_failed_count, is_active, created_at, updated_at)
            VALUES ('0193f0a0-0000-7000-8000-000000000001', 'a@example.test', 'A@EXAMPLE.TEST', 'a@example.test',
                'A@EXAMPLE.TEST', 'A', 's', 'c', true, true, 0, true, now(), now());
            INSERT INTO workspaces (id, name, slug, created_at, updated_at)
            VALUES ('0193f0a0-0000-7000-8000-0000000000a1', 'One', 'one', now(), now());
            INSERT INTO investigations (id, workspace_id, created_by_user_id, title, status, created_at, updated_at,
                incident_started_at, incident_ended_at)
            SELECT id::uuid, '0193f0a0-0000-7000-8000-0000000000a1', '0193f0a0-0000-7000-8000-000000000001', 'Latency',
                'Completed', now(), now(), now() - interval '1 hour', now()
            FROM (VALUES ('0193f0a0-0000-7000-8000-0000000000b1'), ('0193f0a0-0000-7000-8000-0000000000b2')) AS x (id);
            INSERT INTO rca_documents (id, workspace_id, investigation_id, result_version, status, revision, created_by_user_id,
                updated_by_user_id, created_at, updated_at, summary, impact, timeline, findings, cause, other_causes, fixes,
                next_steps, open_questions)
            VALUES
                (gen_random_uuid(), '0193f0a0-0000-7000-8000-0000000000a1', '0193f0a0-0000-7000-8000-0000000000b1', 1, 'Draft', 1,
                '0193f0a0-0000-7000-8000-000000000001', '0193f0a0-0000-7000-8000-000000000001', now(), now(),
                'Summary', 'Impact', 'Timeline', repeat('f', 10000), 'Cause', 'Others', 'Fixes', 'Steps', 'Questions'),
                (gen_random_uuid(), '0193f0a0-0000-7000-8000-0000000000a1', '0193f0a0-0000-7000-8000-0000000000b2', 1, 'Draft', 1,
                '0193f0a0-0000-7000-8000-000000000001', '0193f0a0-0000-7000-8000-000000000001', now(), now(),
                '', '', '', '', 'Only a cause', '', '', '', '');
            UPDATE rca_documents SET status = 'Approved', approved_at = now(),
                approved_by_user_id = '0193f0a0-0000-7000-8000-000000000001';
            """);

        await PostgresDatabase.MigrateAsync(database.ConnectionString, Token);

        Assert.Equal(
            $"Summary|Impact|Timeline\n\nCause|Fixes|{new string('f', 10_000)}\n\nOther causes considered:\nOthers\n\nNext checks:\nSteps|Questions",
            await SectionsAsync(database, "b1"));
        Assert.Equal("||Only a cause|||", await SectionsAsync(database, "b2"));
        Assert.Equal(2L, await ScalarAsync(database,
            "SELECT count(*) FROM rca_documents WHERE status = 'Draft' AND approved_at IS NULL AND revision = 2"));

        await scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>()
            .GetService<IMigrator>().MigrateAsync("20261229151439_AddRcaDocuments", Token);

        Assert.Equal("Timeline\n\nCause", await ScalarAsync(database, "SELECT cause FROM rca_documents WHERE summary = 'Summary'"));
    }

    private static Task<object?> SectionsAsync(PostgresDatabase database, string investigation) => ScalarAsync(database, $"""
        SELECT concat_ws('|', problem, impact, cause_chain, remediations, investigation, open_questions)
        FROM rca_documents WHERE investigation_id = '0193f0a0-0000-7000-8000-0000000000{investigation}'
        """);

    private static async Task<object?> ScalarAsync(PostgresDatabase database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        return await command.ExecuteScalarAsync(Token);
    }
}
