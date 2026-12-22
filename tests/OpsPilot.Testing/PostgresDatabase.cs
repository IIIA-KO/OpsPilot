using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace OpsPilot.Testing;

public sealed class PostgresDatabase : IAsyncDisposable
{
    public const string Image = "postgres:17.12";

    private static readonly Lazy<Task<PostgreSqlContainer>> Server = new(StartServerAsync);

    private PostgresDatabase(string connectionString)
    {
        this.ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public static async Task<PostgresDatabase> CreateAsync(
        bool migrate = true,
        CancellationToken cancellationToken = default
    )
    {
        PostgreSqlContainer server = await Server.Value;
        string name = $"test_{Guid.NewGuid():N}";

        await using (var connection = new NpgsqlConnection(server.GetConnectionString()))
        {
            await connection.OpenAsync(cancellationToken);
            await using NpgsqlCommand command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE {name}";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var builder = new NpgsqlConnectionStringBuilder(server.GetConnectionString()) { Database = name };
        var database = new PostgresDatabase(builder.ConnectionString);

        if (migrate)
        {
            await MigrateAsync(database.ConnectionString, cancellationToken);
        }

        return database;
    }

    public static async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = connectionString)
            .BuildServiceProvider();
        await services.GetRequiredService<DatabaseMigrator>().MigrateAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await using var connection = new NpgsqlConnection(this.ConnectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    private static async Task<PostgreSqlContainer> StartServerAsync()
    {
        PostgreSqlContainer server = new PostgreSqlBuilder(Image)
            .WithCommand("-c", "max_connections=300")
            .Build();
        await server.StartAsync();

        return server;
    }
}
