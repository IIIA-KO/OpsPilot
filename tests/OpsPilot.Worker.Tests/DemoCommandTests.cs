using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Application.Security;
using OpsPilot.Hosting.Logging;
using OpsPilot.Testing;
using OpsPilot.Worker.Commands;
using OpsPilot.Worker.Extensions;
using Serilog;

namespace OpsPilot.Worker.Tests;

public sealed class DemoCommandTests : IAsyncLifetime
{
    private const string Key = "sk-demo-canary-Zx81";

    private static readonly string[] SetAnthropic = ["set-demo-ai", "--type", "anthropic", "--model", "model-one"];

    private readonly LogCapture _logs = new();
    private PostgresDatabase? _database;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        this._database = await PostgresDatabase.CreateAsync(cancellationToken: Token);
    }

    public async ValueTask DisposeAsync()
    {
        if (this._database is not null)
        {
            await this._database.DisposeAsync();
        }
    }

    [Fact]
    public async Task PrepareDemo_ShouldCreateTheDemoOnce_EvenWhenRunTwiceAtTheSameTime()
    {
        await using WebApplication app = this.Build();

        CommandRun[] together = await Task.WhenAll(RunAsync(app, null, "prepare-demo"), RunAsync(app, null, "prepare-demo"));
        CommandRun again = await RunAsync(app, null, "prepare-demo");

        Assert.Equal([0, 0, 0], together.Append(again).Select(x => x.ExitCode));
        Assert.Equal(1L, await this.CountAsync("workspaces WHERE slug = 'opspilot-demo' AND name = 'OpsPilot Demo'"));
        Assert.Equal(2L, await this.CountAsync("users"));
        Assert.Equal(1L, await this.CountAsync("workspace_memberships m JOIN users u ON u.id = m.user_id WHERE u.email = 'operator@demo.invalid' AND m.role = 'Owner'"));
        Assert.Equal(1L, await this.CountAsync("workspace_memberships m JOIN users u ON u.id = m.user_id WHERE u.email = 'visitor@demo.invalid' AND m.role = 'Member'"));
        Assert.Equal(2L, await this.CountAsync("integrations WHERE encrypted_credentials IS NULL AND name IN ('Demo Prometheus', 'Demo Loki')"));
    }

    [Fact]
    public async Task PrepareDemo_ShouldAddWhatIsMissing()
    {
        await using WebApplication app = this.Build();
        await RunAsync(app, null, "prepare-demo");
        await this.ExecuteAsync("DELETE FROM integrations WHERE name = 'Demo Loki'");
        await this.ExecuteAsync("DELETE FROM workspace_memberships WHERE role = 'Member'");
        await this.ExecuteAsync("DELETE FROM users WHERE email = 'visitor@demo.invalid'");

        CommandRun run = await RunAsync(app, null, "prepare-demo");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(2L, await this.CountAsync("users"));
        Assert.Equal(2L, await this.CountAsync("integrations"));
    }

    [Theory]
    [InlineData("INSERT INTO workspaces (id, name, slug, is_active, created_at, updated_at) VALUES (gen_random_uuid(), 'Real', 'real', true, now(), now())", "needs a database of its own")]
    [InlineData("UPDATE workspace_memberships SET role = 'Admin' WHERE role = 'Member'", "another role or membership")]
    [InlineData("UPDATE users SET is_active = false WHERE email = 'visitor@demo.invalid'", "another role or membership")]
    [InlineData("UPDATE users SET is_active = false WHERE email = 'operator@demo.invalid'", "another role or membership")]
    public async Task PrepareDemo_ShouldRefuseAnUnexpectedState(string change, string message)
    {
        await using WebApplication app = this.Build();
        await RunAsync(app, null, "prepare-demo");
        await this.ExecuteAsync("DELETE FROM integrations");
        await this.ExecuteAsync(change);

        CommandRun run = await RunAsync(app, null, "prepare-demo");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(message, run.Error);
        Assert.Equal(0L, await this.CountAsync("integrations"));
    }

    [Theory]
    [InlineData("Demo:Enabled", "false", "Demo:Enabled is false")]
    [InlineData("Security:IntegrationEndpoints:AllowedHosts:1", "prometheus", "AllowedHosts must list")]
    [InlineData("Demo:PrometheusUrl", "http://10.0.0.5:9090", "AllowedHosts")]
    [InlineData("Authentication:RegistrationEnabled", "true", "Authentication:RegistrationEnabled")]
    public async Task PrepareDemo_ShouldCreateNothing_WhenTheConfigurationIsNotForADemo(
        string setting,
        string value,
        string message
    )
    {
        await using WebApplication app = this.Build(new() { [setting] = value });

        CommandRun run = await RunAsync(app, null, "prepare-demo");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(message, run.Error);
        Assert.Equal(0L, await this.CountAsync("workspaces"));
        Assert.Equal(0L, await this.CountAsync("users"));
    }

    [Fact]
    public async Task SetDemoAI_ShouldReplaceTheOneProviderAndEnableAnalysis()
    {
        await using WebApplication app = this.Build();
        await RunAsync(app, null, "prepare-demo");

        CommandRun first = await RunAsync(app, Key, SetAnthropic);
        CommandRun second = await RunAsync(app, string.Empty, "set-demo-ai", "--type", "OpenAICompatible", "--model", "model-two", "--base-url", "https://ai.test.invalid/v1");

        Assert.Equal((0, 0), (first.ExitCode, second.ExitCode));
        Assert.Equal(1L, await this.CountAsync("ai_providers WHERE deleted_at IS NULL"));
        Assert.Equal(1L, await this.CountAsync("ai_providers WHERE deleted_at IS NULL AND model = 'model-two' AND encrypted_api_key IS NULL AND consented_at IS NOT NULL"));
        Assert.Equal(0L, await this.CountAsync("ai_providers WHERE deleted_at IS NOT NULL AND encrypted_api_key IS NOT NULL"));
        Assert.Equal(1L, await this.CountAsync("workspaces w JOIN ai_providers p ON p.id = w.default_ai_provider_id WHERE w.ai_analysis_enabled AND p.model = 'model-two'"));
        this.AssertKeyNowhere(first, second);
    }

    [Theory]
    [InlineData("anthropic", "")]
    [InlineData("OpenAICompatible", Key)]
    public async Task SetDemoAI_ShouldKeepTheOldProvider_WhenTheNewOneIsRefused(string type, string key)
    {
        await using WebApplication app = this.Build();
        await RunAsync(app, null, "prepare-demo");
        await RunAsync(app, Key, SetAnthropic);

        CommandRun run = await RunAsync(app, key, "set-demo-ai", "--type", type, "--model", "model-two");

        Assert.Equal(1, run.ExitCode);
        Assert.Equal(1L, await this.CountAsync("ai_providers WHERE deleted_at IS NULL AND model = 'model-one' AND encrypted_api_key IS NOT NULL"));
        this.AssertKeyNowhere(run);
    }

    [Fact]
    public async Task SetDemoAI_ShouldFail_BeforeTheDemoIsPrepared()
    {
        await using WebApplication app = this.Build();

        CommandRun run = await RunAsync(app, Key, SetAnthropic);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("not prepared", run.Error);
        this.AssertKeyNowhere(run);
    }

    [Theory]
    [InlineData("prepare-demo", "--force")]
    [InlineData("set-demo-ai", "--type", "1", "--model", "m")]
    [InlineData("set-demo-ai", "--type", "anthropic")]
    [InlineData("set-demo-ai", "--type", "anthropic", "--model", "m", "--api-key", Key)]
    public async Task DemoCommands_ShouldPrintUsageWithoutValues_WhenArgumentsAreWrong(params string[] arguments)
    {
        await using WebApplication app = this.Build();

        CommandRun run = await RunAsync(app, Key, arguments);

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("Usage:", run.Error);
        this.AssertKeyNowhere(run);
    }

    [Fact]
    public async Task Maintenance_ShouldDeleteOldDemoInvestigationsOnlyInADemo()
    {
        await using WebApplication app = this.Build();
        await RunAsync(app, null, "prepare-demo");
        await this.ExecuteAsync(
            """
            INSERT INTO investigations (id, workspace_id, created_by_user_id, title, status, created_at, updated_at,
                incident_started_at, incident_ended_at)
            SELECT gen_random_uuid(), w.id, u.id, 'Old', 'Completed', now() - interval '25 hours', now(),
                now() - interval '26 hours', now() - interval '25 hours'
            FROM workspaces w, users u WHERE u.email = 'visitor@demo.invalid'
            """
        );
        await using TestDatabase other = await TestDatabase.CreateAsync();

        await using (TestWorker off = await TestWorker.StartAsync(other, extraSettings: new()
        {
            ["ConnectionStrings:DefaultConnection"] = this._database!.ConnectionString,
        }))
        {
            await this.ExecuteAsync("INSERT INTO idempotency_records (id, workspace_id, user_id, operation_name, idempotency_key, request_hash, resource_id, created_at, expires_at) SELECT gen_random_uuid(), w.id, u.id, 'o', 'k', 'h', gen_random_uuid(), now() - interval '2 days', now() - interval '1 day' FROM workspaces w, users u LIMIT 1");
            await Wait.UntilAsync(async () => await this.CountAsync("idempotency_records") == 0, "maintenance has run");
            Assert.Equal(1L, await this.CountAsync("investigations"));
        }

        Dictionary<string, string?> demo = this.Settings();
        await using TestWorker on = await TestWorker.StartAsync(other, extraSettings: demo);
        await Wait.UntilAsync(async () => await this.CountAsync("investigations") == 0, "the old investigation is deleted");
    }

    private Dictionary<string, string?> Settings() =>
        new()
        {
            ["ConnectionStrings:DefaultConnection"] = this._database!.ConnectionString,
            ["Demo:Enabled"] = "true",
            ["Demo:Mode"] = "Live",
            ["Security:IntegrationEndpoints:AllowedHosts:0"] = "prometheus",
            ["Security:IntegrationEndpoints:AllowedHosts:1"] = "loki",
            ["Security:CredentialEncryption:Key"] = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)i).ToArray()),
        };

    private WebApplication Build(Dictionary<string, string?>? overrides = null)
    {
        Dictionary<string, string?> settings = this.Settings();
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings[key] = value;
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.Configuration.AddInMemoryCollection(settings);
        builder.ConfigureWorker();
        builder.Services.AddSerilog(
            (services, configuration) => configuration.WriteRedactedJson(
                services.GetRequiredService<SensitiveDataRedactor>(),
                this._logs
            ),
            preserveStaticLogger: true
        );

        return builder.Build();
    }

    private static async Task<CommandRun> RunAsync(WebApplication app, string? input, params string[] arguments)
    {
        using var reader = new StringReader(input is null ? string.Empty : input + "\n");
        using var output = new StringWriter();
        using var error = new StringWriter();
        var console = new CommandConsole(reader, output, error, true, () => throw new InvalidOperationException());

        int exitCode = await OperatorCommands.RunAsync(app.Services, arguments, console, Token);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    private void AssertKeyNowhere(params CommandRun[] runs)
    {
        Assert.All(runs, run => Assert.DoesNotContain(Key, run.Output + run.Error));
        Assert.DoesNotContain(Key, this._logs.Text);
    }

    private async Task<long> CountAsync(string from)
    {
        await using var connection = new NpgsqlConnection(this._database!.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {from}", connection);

        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this._database!.ConnectionString);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error);
}
