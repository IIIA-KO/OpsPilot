using System.Diagnostics;
using Npgsql;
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

    private static async Task<(int ExitCode, string Output)> RunAsync(string? connectionString, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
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
