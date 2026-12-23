using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class AuthenticationMigrationTests
{
    private const string First = "0193f0a0-0000-7000-8000-000000000001";
    private const string Second = "0193f0a0-0000-7000-8000-000000000002";
    private const string Workspace = "0193f0a0-0000-7000-8000-0000000000a1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migration_ShouldKeepAndBackfillExistingRows()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(migrate: false, Token);
        await MigrateToInitialAsync(database, "  Jose@Example.test ", "second@example.test");
        await ExecuteAsync(database, $"""
            INSERT INTO workspaces (id, name, slug, created_at, updated_at)
            VALUES ('{Workspace}', 'One', 'one', now(), now());
            INSERT INTO workspace_memberships (id, workspace_id, user_id, role, created_at)
            VALUES (gen_random_uuid(), '{Workspace}', '{First}', 'Owner', now());
            INSERT INTO investigations (id, workspace_id, created_by_user_id, title, status, created_at, updated_at,
                incident_started_at, incident_ended_at)
            VALUES (gen_random_uuid(), '{Workspace}', '{First}', 'Latency', 'Queued', now(), now(),
                now() - interval '1 hour', now());
            """);

        await PostgresDatabase.MigrateAsync(database.ConnectionString, Token);

        Assert.Equal(1L, await ScalarAsync(database, $"""
            SELECT count(*) FROM users WHERE id = '{First}'
                AND email = 'Jose@Example.test' AND user_name = email
                AND normalized_email = 'JOSE@EXAMPLE.TEST' AND normalized_user_name = normalized_email
                AND length(security_stamp) > 0 AND length(concurrency_stamp) > 0
                AND password_hash IS NULL AND lockout_enabled AND access_failed_count = 0 AND is_active
            """));
        Assert.Equal(2L, await ScalarAsync(database, "SELECT count(DISTINCT security_stamp) FROM users"));
        Assert.Equal(1L, await ScalarAsync(database, "SELECT count(*) FROM workspace_memberships"));
        Assert.Equal(1L, await ScalarAsync(database, "SELECT count(*) FROM investigations"));
        Assert.Equal(5L, await ScalarAsync(database, """
            SELECT count(*) FROM information_schema.columns
            WHERE table_name = 'users' AND is_nullable = 'NO' AND column_default IS NULL AND column_name IN
                ('user_name', 'normalized_user_name', 'normalized_email', 'security_stamp', 'concurrency_stamp')
            """));
    }

    [Fact]
    public async Task Migration_ShouldFailWithoutChanges_WhenEmailsDifferOnlyByCase()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(migrate: false, Token);
        await MigrateToInitialAsync(database, "Carol@example.test", "carol@example.test");

        MigrationRefusedException refused = await Assert.ThrowsAsync<MigrationRefusedException>(
            () => PostgresDatabase.MigrateAsync(database.ConnectionString, Token));

        PostgresException exception = Assert.IsType<PostgresException>(refused.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
        Assert.Contains("differ only by case", exception.MessageText);
        Assert.DoesNotContain("carol", exception.MessageText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2L, await ScalarAsync(database, "SELECT count(*) FROM users"));
        Assert.Equal(1L, await ScalarAsync(database, """SELECT count(*) FROM "__EFMigrationsHistory" """));
        Assert.Equal(0L, await ScalarAsync(database,
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'users' AND column_name = 'user_name'"));
    }

    [Theory]
    [InlineData("jos\u00e9@example.test")]
    [InlineData("\u043e\u043b\u0435\u043d\u0430@example.test")]
    [InlineData("\u212a@example.test")]
    public async Task Migration_ShouldFailWithoutChanges_WhenAnEmailIsNotAscii(string email)
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(migrate: false, Token);
        await MigrateToInitialAsync(database, email, "second@example.test");

        MigrationRefusedException refused = await Assert.ThrowsAsync<MigrationRefusedException>(
            () => PostgresDatabase.MigrateAsync(database.ConnectionString, Token));

        Assert.Equal(DatabaseMigrator.NonAsciiEmailMessage, refused.Message);
        Assert.DoesNotContain("@", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1L, await ScalarAsync(database, """SELECT count(*) FROM "__EFMigrationsHistory" """));
    }

    private static async Task MigrateToInitialAsync(PostgresDatabase database, string firstEmail, string secondEmail)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = database.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        OpsPilotDbContext context = scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();
        await context.GetService<IMigrator>().MigrateAsync("InitialSchema", Token);

        await ExecuteAsync(database, $"""
            INSERT INTO users (id, email, display_name, created_at, updated_at)
            VALUES ('{First}', '{firstEmail}', 'First', now(), now()),
                   ('{Second}', '{secondEmail}', 'Second', now(), now());
            """);
    }

    private static async Task ExecuteAsync(PostgresDatabase database, string sql) => await ScalarAsync(database, sql);

    private static async Task<object?> ScalarAsync(PostgresDatabase database, string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        return await command.ExecuteScalarAsync(Token);
    }
}
