using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Worker.Tests;

public sealed class ProcessTests
{
    private const string Canary = "Zq9-leak-canary";

    [Fact]
    public async Task Migrate_ShouldApplyMigrationsRepeatedly()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );

        (int first, string firstOutput) = await RunAsync(database.ConnectionString, "migrate");
        (int second, _) = await RunAsync(database.ConnectionString, "migrate");

        Assert.Equal(0, first);
        Assert.Equal(0, second);
        Assert.DoesNotContain("Now listening on", firstOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("started", firstOutput, StringComparison.OrdinalIgnoreCase);
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM background_jobs", connection);
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("wrong password")]
    [InlineData("unknown keyword")]
    [InlineData("not a connection string")]
    public async Task Migrate_ShouldFailWithoutPrintingConnectionString(string problem)
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        string connectionString = problem switch
        {
            "wrong password" => new NpgsqlConnectionStringBuilder(database.ConnectionString) { Password = Canary }
                .ConnectionString,
            "unknown keyword" => $"Host=127.0.0.1;{Canary}=1",
            _ => Canary,
        };

        (int exitCode, string output) = await RunAsync(connectionString, "migrate", "--Extra:Setting=1");

        Assert.Equal(1, exitCode);
        Assert.Contains("Database migration failed", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Migrate_ShouldFail_WhenConnectionStringIsMissing()
    {
        (int exitCode, string output) = await RunAsync(null, "migrate");

        Assert.Equal(1, exitCode);
        Assert.Contains("Database migration failed", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenConnectionStringIsMissing()
    {
        (int exitCode, string output) = await RunAsync(null);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("ConnectionStrings:DefaultConnection is required.", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFailWithoutPrintingConnectionString_WhenItIsMalformed()
    {
        (int exitCode, string output) = await RunAsync($"Host=127.0.0.1;Password=abc;{Canary}=1");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("is not a valid connection string.", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("MaximumConcurrentJobs", "0")]
    [InlineData("PollingIntervalMilliseconds", "0")]
    [InlineData("LeaseDurationSeconds", "10")]
    [InlineData("LeaseDurationSeconds", "86401")]
    public async Task Startup_ShouldFail_WhenJobOptionsAreInvalid(string name, string value)
    {
        (int exitCode, string output) = await RunAsync(
            $"Host=127.0.0.1;Port=1;Username=opspilot;Password={Canary}",
            $"--BackgroundJobs:{name}={value}"
        );

        Assert.NotEqual(0, exitCode);
        Assert.Contains("BackgroundJobs needs positive limits", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateOwner_ShouldReadThePasswordFromPipedInputAndNeverPrintIt()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            cancellationToken: TestContext.Current.CancellationToken
        );
        string[] command =
            ["create-owner", "--email", "owner@example.test", "--name", "Owner", "--workspace", "Platform"];

        (int created, string output) = await RunWithInputAsync(database.ConnectionString, Canary + "\n", command);
        (int repeated, string refusal) = await RunWithInputAsync(database.ConnectionString, Canary + "\n", command);

        Assert.Equal(0, created);
        Assert.Equal(1, repeated);
        Assert.Equal(
            "Created the account and the workspace 'platform' with the account as Owner." + Environment.NewLine,
            output
        );
        Assert.Equal("An account with this email already exists." + Environment.NewLine, refusal);
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var query = new NpgsqlCommand(
            "SELECT count(*) FROM users WHERE password_hash IS NOT NULL",
            connection
        );
        Assert.Equal(1L, await query.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("--password", Canary)]
    [InlineData("-p", Canary)]
    [InlineData("--password=" + Canary)]
    public async Task CreateOwner_ShouldPrintUsageWithoutValues_WhenPasswordIsAnArgument(params string[] arguments)
    {
        (int exitCode, string output) = await RunAsync(null, ["create-owner", .. arguments]);

        Assert.Equal(2, exitCode);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownCommand_ShouldPrintUsageWithoutStartingTheWorker()
    {
        (int exitCode, string output) = await RunAsync(null, "create-ownr", "--email", Canary);

        Assert.Equal(2, exitCode);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.Ordinal);
        Assert.DoesNotContain("Now listening on", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "Apply the migrations first.")]
    [InlineData("InitialSchema", "Apply the migrations first.")]
    public async Task Command_ShouldAskForMigrations_WhenSchemaIsNotCurrent(string? migration, string message)
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        if (migration is not null)
        {
            await MigrateToAsync(database.ConnectionString, migration);
        }

        (int exitCode, string output) = await RunWithInputAsync(
            database.ConnectionString,
            null,
            "disable-user", "--email", "owner@example.test"
        );

        Assert.Equal(1, exitCode);
        Assert.Contains(message, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_ShouldPrintTheInvalidSetting_WhenConnectionStringIsMalformed()
    {
        (int exitCode, string output) = await RunAsync(
            $"Host=127.0.0.1;Password=abc;{Canary}=1",
            "disable-user", "--email", "owner@example.test"
        );

        Assert.Equal(1, exitCode);
        Assert.Contains("ConnectionStrings:DefaultConnection is not a valid", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Command_ShouldPrintOnlyTheExceptionType_WhenTheDatabaseIsUnreachable()
    {
        (int exitCode, string output) = await RunAsync(
            $"Host=127.0.0.1;Port=1;Password={Canary};Timeout=2",
            "disable-user", "--email", "owner@example.test"
        );

        Assert.Equal(1, exitCode);
        Assert.Contains("The command failed with", output, StringComparison.Ordinal);
        Assert.DoesNotContain(Canary, output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SQLSTATE", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Migrate_ShouldExplainNonAsciiEmails()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        await MigrateToAsync(database.ConnectionString, "InitialSchema");
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO users (id, email, display_name, created_at, updated_at)
                VALUES (gen_random_uuid(), 'jos' || U&'\00E9' || '@example.test', 'User', now(), now())
                """,
                connection
            );
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        (int exitCode, string output) = await RunAsync(database.ConnectionString, "migrate");

        Assert.Equal(1, exitCode);
        Assert.Contains("characters outside ASCII", output, StringComparison.Ordinal);
        Assert.DoesNotContain("@example.test", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PostgreSQL is reachable", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Migrate_ShouldExplainDuplicateEmails()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        await MigrateToAsync(database.ConnectionString, "InitialSchema");
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO users (id, email, display_name, created_at, updated_at)
                SELECT gen_random_uuid(), email, 'User', now(), now()
                FROM (VALUES ('Carol@example.test'), ('carol@example.test')) AS emails (email)
                """,
                connection
            );
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        (int exitCode, string output) = await RunAsync(database.ConnectionString, "migrate");

        Assert.Equal(1, exitCode);
        Assert.Contains("differ only by case", output, StringComparison.Ordinal);
        Assert.DoesNotContain("carol@", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PostgreSQL is reachable", output, StringComparison.Ordinal);
    }

    private static async Task MigrateToAsync(string connectionString, string migration)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = connectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>()
            .GetService<IMigrator>()
            .MigrateAsync(migration, TestContext.Current.CancellationToken);
    }

    private static Task<(int ExitCode, string Output)> RunAsync(string? connectionString, params string[] arguments) =>
        RunWithInputAsync(connectionString, null, arguments);

    private static async Task<(int ExitCode, string Output)> RunWithInputAsync(
        string? connectionString,
        string? input,
        params string[] arguments
    )
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "OpsPilot.Worker.dll"));
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DOTNET_ENVIRONMENT"] = "Testing";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment.Remove("ConnectionStrings__DefaultConnection");
        if (connectionString is not null)
        {
            start.Environment["ConnectionStrings__DefaultConnection"] = connectionString;
        }

        using var process = new Process { StartInfo = start };
        process.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);

            return (process.ExitCode, await output + await error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}
