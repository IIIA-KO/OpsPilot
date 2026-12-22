using DotNet.Testcontainers.Builders;
using Npgsql;
using OpsPilot.Testing;
using Testcontainers.PostgreSql;

namespace OpsPilot.Infrastructure.Tests;

public sealed class ApplicationRoleTests
{
    private const string Password = "it's-a-test";

    [Fact]
    public async Task InitScript_ShouldCreateApplicationRoleThatIsNotSuperuser()
    {
        await using PostgreSqlContainer server = new PostgreSqlBuilder(PostgresDatabase.Image)
            .WithDatabase("opspilot")
            .WithUsername("postgres")
            .WithPassword(Password)
            .WithResourceMapping(FilePath.Of(InitScript()), DirectoryPath.Of("/docker-entrypoint-initdb.d/"))
            .Build();
        await server.StartAsync(TestContext.Current.CancellationToken);
        var application = new NpgsqlConnectionStringBuilder(server.GetConnectionString()) { Username = "opspilot" };

        await PostgresDatabase.MigrateAsync(application.ConnectionString, TestContext.Current.CancellationToken);

        await using var connection = new NpgsqlConnection(application.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication FROM pg_roles WHERE rolname = current_user";
        Assert.Equal(false, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        await using var superuser = new NpgsqlConnection(server.GetConnectionString());
        await Assert.ThrowsAsync<PostgresException>(() => superuser.OpenAsync(TestContext.Current.CancellationToken));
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
