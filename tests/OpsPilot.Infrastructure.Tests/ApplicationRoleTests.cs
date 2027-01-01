using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Npgsql;
using OpsPilot.Testing;
using Testcontainers.PostgreSql;

namespace OpsPilot.Infrastructure.Tests;

public sealed class ApplicationRoleTests
{
    private const string Script = "/docker-entrypoint-initdb.d/init-app-role.sh";
    private const string OwnerPassword = "it's-a-test";
    private const string ApplicationPassword = "it's-another-test";

    [Fact]
    public async Task InitScript_ShouldCreateRolesThatAreNotSuperuser()
    {
        await using PostgreSqlContainer server = await StartAsync(new PostgreSqlBuilder(PostgresDatabase.Image)
            .WithDatabase("opspilot")
            .WithUsername("postgres")
            .WithPassword(OwnerPassword)
            .WithEnvironment("POSTGRES_APP_PASSWORD", ApplicationPassword)
            .WithResourceMapping(FilePath.Of(InitScript()), DirectoryPath.Of("/docker-entrypoint-initdb.d/")));

        await PostgresDatabase.MigrateAsync(As(server, "opspilot", OwnerPassword), Token);

        Assert.Equal(
            0L,
            await ScalarAsync(
                As(server, "opspilot", OwnerPassword),
                "SELECT count(*) FROM pg_roles WHERE rolname LIKE 'opspilot%' AND (rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication)"
            )
        );
        await AssertOnlyRowsAsync(As(server, "opspilot_app", ApplicationPassword));
        await using var superuser = new NpgsqlConnection(server.GetConnectionString());
        await Assert.ThrowsAsync<PostgresException>(() => superuser.OpenAsync(Token));
    }

    [Fact]
    public async Task InitScript_ShouldUpgradeAnInstallationThatHasOnlyTheOwner()
    {
        await using PostgreSqlContainer server = await StartAsync(new PostgreSqlBuilder(PostgresDatabase.Image)
            .WithDatabase("opspilot")
            .WithUsername("postgres")
            .WithPassword(OwnerPassword)
            .WithEnvironment("POSTGRES_APP_PASSWORD", ApplicationPassword));
        await ExecuteAsync(server.GetConnectionString(), "CREATE ROLE opspilot LOGIN PASSWORD 'old'; ALTER DATABASE opspilot OWNER TO opspilot");
        await PostgresDatabase.MigrateAsync(As(server, "opspilot", "old"), Token);

        await server.CopyAsync(await File.ReadAllBytesAsync(InitScript(), Token), Script, ct: Token);
        await RunAsync(server, "bash", Script);
        await RunAsync(server, "bash", Script);
        await PostgresDatabase.MigrateAsync(As(server, "opspilot", OwnerPassword), Token);

        await AssertOnlyRowsAsync(As(server, "opspilot_app", ApplicationPassword));
    }

    [Fact]
    public async Task InitScript_ShouldWork_WhenTheAdministratorIsNotSuperuser()
    {
        await using PostgreSqlContainer server = await StartAsync(new PostgreSqlBuilder(PostgresDatabase.Image)
            .WithDatabase("opspilot")
            .WithUsername("postgres")
            .WithPassword(OwnerPassword)
            .WithEnvironment("POSTGRES_APP_PASSWORD", ApplicationPassword));
        await ExecuteAsync(server.GetConnectionString(), "CREATE ROLE administrator LOGIN CREATEDB CREATEROLE; ALTER DATABASE opspilot OWNER TO administrator");

        await server.CopyAsync(await File.ReadAllBytesAsync(InitScript(), Token), Script, ct: Token);
        await RunAsync(server, "env", "POSTGRES_USER=administrator", "bash", Script);
        await RunAsync(server, "env", "POSTGRES_USER=administrator", "bash", Script);
        await PostgresDatabase.MigrateAsync(As(server, "opspilot", OwnerPassword), Token);

        await AssertOnlyRowsAsync(As(server, "opspilot_app", ApplicationPassword));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task AssertOnlyRowsAsync(string application)
    {
        Assert.Equal(
            0L,
            await ScalarAsync(
                application,
                """
                SELECT count(*) FROM pg_tables
                WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory'
                  AND NOT (has_table_privilege(format('%I.%I', schemaname, tablename), 'SELECT')
                    AND has_table_privilege(format('%I.%I', schemaname, tablename), 'INSERT')
                    AND has_table_privilege(format('%I.%I', schemaname, tablename), 'UPDATE')
                    AND has_table_privilege(format('%I.%I', schemaname, tablename), 'DELETE'))
                """
            )
        );
        Assert.Equal(0L, await ScalarAsync(application, "SELECT count(*) FROM audit_events"));

        // The API of the local Docker setup migrates at its start, and must start when there is nothing to do.
        await PostgresDatabase.MigrateAsync(application, Token);

        foreach (string statement in new[]
        {
            "CREATE TABLE extra (id int)",
            "ALTER TABLE users ADD COLUMN extra int",
            "DROP TABLE audit_events",
            "TRUNCATE audit_events",
            "DELETE FROM \"__EFMigrationsHistory\"",
            "CREATE ROLE extra",
            "SET ROLE opspilot",
        })
        {
            PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(application, statement));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    private static async Task<PostgreSqlContainer> StartAsync(PostgreSqlBuilder builder)
    {
        PostgreSqlContainer server = builder.Build();
        await server.StartAsync(Token);

        return server;
    }

    private static async Task RunAsync(PostgreSqlContainer server, params string[] command)
    {
        ExecResult result = await server.ExecAsync(command, Token);
        Assert.True(result.ExitCode == 0, result.Stderr);
    }

    private static string As(PostgreSqlContainer server, string role, string password) =>
        new NpgsqlConnectionStringBuilder(server.GetConnectionString()) { Username = role, Password = password }.ConnectionString;

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        return await command.ExecuteScalarAsync(Token);
    }

    private static string InitScript()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "OpsPilot.slnx")))
        {
            root = root.Parent ?? throw new InvalidOperationException("The repository root was not found.");
        }

        return Path.Combine(root.FullName, "deploy/docker/postgres/init-app-role.sh");
    }
}
