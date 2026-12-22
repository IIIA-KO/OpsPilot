using System.Reflection;
using Microsoft.Extensions.Options;
using Npgsql;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class StartupValidationTests
{
    private const string UserId = "0193f0a0-0000-7000-8000-000000000101";
    private const string WorkspaceId = "0193f0a0-0000-7000-8000-0000000001a1";

    private const string ConnectionSetting =
        "--ConnectionStrings:DefaultConnection=Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none";

    private static readonly Lazy<string> ContentRoot = new(CreateContentRoot);

    [Fact]
    public async Task Startup_ShouldFail_WhenDevelopmentAuthenticationIsEnabledOutsideDevelopment()
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", ConnectionSetting, "--Authentication:Development:Enabled=true"));

        Assert.Contains("Authentication:Development:Enabled", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData()]
    [InlineData("--Authentication:Development:Users:9:Workspaces:0:Role=7")]
    public async Task Startup_ShouldFail_WhenDevelopmentMembershipHasNoKnownRole(params string[] role)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync(
                "Development",
                [
                    ConnectionSetting,
                    "--Authentication:Development:Enabled=true",
                    $"--Authentication:Development:Users:9:Id={UserId}",
                    $"--Authentication:Development:Users:9:Workspaces:0:WorkspaceId={WorkspaceId}",
                    .. role,
                ]
            ));

        Assert.Contains("needs a Role", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--Investigations:MaximumTimeRangeHours=0", "Investigations")]
    [InlineData("--Investigations:DefaultPageSize=500", "Investigations")]
    [InlineData("--RateLimiting:InvestigationCreation:PermitLimit=0", "RateLimiting:InvestigationCreation")]
    [InlineData("--BackgroundJobs:MaximumAttempts=0", "BackgroundJobs")]
    public async Task Startup_ShouldFail_WhenLimitsAreInvalid(string setting, string section)
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", ConnectionSetting, setting));

        Assert.Contains(section, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenConnectionStringIsMissing()
    {
        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            StartAsync("Production", "--ConnectionStrings:DefaultConnection="));

        Assert.Equal("ConnectionStrings:DefaultConnection is required.", exception.Message);
    }

    [Fact]
    public async Task Startup_ShouldFailWithoutMigrating_WhenDevelopmentDatabaseIsNotMigrated()
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartAsync(
                "Development",
                $"--ConnectionStrings:DefaultConnection={database.ConnectionString}",
                "--Authentication:Development:Enabled=true",
                $"--Authentication:Development:Users:0:Id={UserId}",
                $"--Authentication:Development:Users:0:Workspaces:0:WorkspaceId={WorkspaceId}",
                "--Authentication:Development:Users:0:Workspaces:0:Role=Member"
            ));

        Assert.Contains("Apply the migrations", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            new NpgsqlConnectionStringBuilder(database.ConnectionString).Password!,
            exception.Message,
            StringComparison.Ordinal
        );
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'";
        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Startup_ShouldFail_WhenRedactionPatternIsInvalid()
    {
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            StartAsync("Production", ConnectionSetting, "--Security:Redaction:AdditionalPatterns:0=(unclosed"));

        Assert.Contains("Security:Redaction:AdditionalPatterns", exception.Message, StringComparison.Ordinal);
    }

    // WebApplicationFactory races the application's own startup failure, so these tests run the real entry point.
    private static async Task StartAsync(string environment, params string[] settings)
    {
        MethodInfo entryPoint = typeof(Program).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The API has no entry point.");
        string[] arguments =
        [
            $"--environment={environment}",
            $"--contentRoot={ContentRoot.Value}",
            "--urls=http://127.0.0.1:0",
            .. settings,
        ];

        await Task
            .Run(() => entryPoint.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [arguments], null))
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private static string CreateContentRoot()
    {
        string directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "startup-content-root")).FullName;
        File.Copy(
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            Path.Combine(directory, "appsettings.json"),
            overwrite: true
        );

        return directory;
    }
}
