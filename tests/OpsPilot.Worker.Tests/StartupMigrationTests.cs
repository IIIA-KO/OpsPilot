using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Npgsql;
using OpsPilot.Testing;
using OpsPilot.Worker.Extensions;

namespace OpsPilot.Worker.Tests;

public sealed class StartupMigrationTests
{
    [Fact]
    public async Task Startup_ShouldMigrateOnce_WhenTwoDevelopmentHostsStartTogether()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        await using WebApplication first = Build(database, "Development");
        await using WebApplication second = Build(database, "Development");

        await Task.WhenAll(
            first.StartAsync(TestContext.Current.CancellationToken),
            second.StartAsync(TestContext.Current.CancellationToken)
        );

        Assert.True(await HasSchemaAsync(database));
    }

    [Fact]
    public async Task Startup_ShouldNotMigrate_WhenEnvironmentIsProduction()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        await using WebApplication worker = Build(database, "Production");

        await worker.StartAsync(TestContext.Current.CancellationToken);

        Assert.False(await HasSchemaAsync(database));
    }

    private static WebApplication Build(PostgresDatabase database, string environment)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environment }
        );
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.ConfigureWorker();

        return builder.Build();
    }

    private static async Task<bool> HasSchemaAsync(PostgresDatabase database)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = "SELECT to_regclass('public.user_sessions') IS NOT NULL";

        return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
