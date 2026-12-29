using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Hosting.Logging;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;
using OpsPilot.Worker.Commands;
using OpsPilot.Worker.Extensions;
using Serilog;

namespace OpsPilot.Worker.Tests;

public sealed class CommandTests : IAsyncLifetime
{
    private const string Password = "Vx4-command-password-canary";
    private const string Canary = "Qm7-argument-canary";

    private static readonly string[] CreateOwner =
        ["create-owner", "--email", "owner@example.test", "--name", "Owner", "--workspace", "Platform Team"];

    private readonly LogCapture _logs = new();
    private PostgresDatabase? _database;
    private WebApplication? _app;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        this._database = await PostgresDatabase.CreateAsync(cancellationToken: Token);
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Testing" }
        );
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = this._database.ConnectionString,
            });
        builder.ConfigureWorker();
        builder.Services.AddSerilog(
            (services, configuration) => configuration.WriteRedactedJson(
                services.GetRequiredService<SensitiveDataRedactor>(),
                this._logs
            ),
            preserveStaticLogger: true
        );
        this._app = builder.Build();
    }

    public async ValueTask DisposeAsync()
    {
        if (this._app is not null)
        {
            await this._app.DisposeAsync();
        }

        if (this._database is not null)
        {
            await this._database.DisposeAsync();
        }
    }

    [Fact]
    public async Task Commands_ShouldCreateAccountsThatCanSignInAndDisableThem()
    {
        CommandRun owner = await this.RunAsync(Password, CreateOwner);
        CommandRun member = await this.RunAsync(
            Password,
            "add-user", "--email=member@example.test", "--name=Member", "--workspace=platform-team", "--role=member"
        );

        Assert.Equal((0, 0), (owner.ExitCode, member.ExitCode));
        Assert.Contains("'platform-team'", owner.Output);
        Assert.Contains("as Member", member.Output);
        Assert.Empty(owner.Error + member.Error);
        Assert.True(await this.CanSignInAsync("owner@example.test"));
        Assert.True(await this.CanSignInAsync("member@example.test"));

        CommandRun disabled = await this.RunAsync(null, "disable-user", "--email", "member@example.test");

        Assert.Equal(0, disabled.ExitCode);
        Assert.False(await this.CanSignInAsync("member@example.test"));
        this.AssertPasswordNowhere(owner, member, disabled);
    }

    [Fact]
    public async Task MemberCommands_ShouldAddChangeAndRemoveAnExistingAccount()
    {
        await this.RunAsync(Password, CreateOwner);
        await this.RunAsync(
            Password,
            "create-owner", "--email", "other@example.test", "--name", "Other", "--workspace", "Second"
        );
        string[] target = ["--email", "other@example.test", "--workspace", "platform-team"];

        CommandRun added = await this.RunAsync(null, ["add-member", .. target, "--role", "viewer"]);
        CommandRun changed = await this.RunAsync(null, ["change-role", .. target, "--role", "Admin"]);
        CommandRun removed = await this.RunAsync(null, ["remove-member", .. target]);
        CommandRun missing = await this.RunAsync(null, ["remove-member", .. target]);

        Assert.Equal((0, 0, 0, 1), (added.ExitCode, changed.ExitCode, removed.ExitCode, missing.ExitCode));
        Assert.Contains("as Viewer", added.Output);
        Assert.Contains("is Admin", changed.Output);
        Assert.Contains("not a member", missing.Error);
    }

    [Fact]
    public async Task EnableUser_ShouldLetADisabledAccountSignInAgain()
    {
        await this.RunAsync(Password, CreateOwner);
        await this.RunAsync(null, "disable-user", "--email", "owner@example.test", "--allow-ownerless");
        Assert.False(await this.CanSignInAsync("owner@example.test"));

        CommandRun enabled = await this.RunAsync(null, "enable-user", "--email", "owner@example.test");

        Assert.Equal(0, enabled.ExitCode);
        Assert.True(await this.CanSignInAsync("owner@example.test"));
    }

    [Fact]
    public async Task ResetPassword_ShouldReplaceTheForgottenPassword()
    {
        await this.RunAsync("a password they forgot", CreateOwner);
        Assert.False(await this.CanSignInAsync("owner@example.test"));

        CommandRun reset = await this.RunAsync(Password, "reset-password", "--email", "owner@example.test");

        Assert.Equal(0, reset.ExitCode);
        Assert.True(await this.CanSignInAsync("owner@example.test"));
        this.AssertPasswordNowhere(reset);
    }

    [Fact]
    public async Task CreateSetupCode_ShouldPrintACodeOnlyWhileThereIsNoWorkspace()
    {
        CommandRun created = await this.RunAsync(null, "create-setup-code");
        await this.RunAsync(Password, CreateOwner);
        CommandRun refused = await this.RunAsync(null, "create-setup-code");

        Assert.Equal((0, 1), (created.ExitCode, refused.ExitCode));
        string code = Regex.Match(created.Output, "Setup code: ([A-Z0-9-]{23})").Groups[1].Value;
        Assert.NotEmpty(code);
        Assert.DoesNotContain(code, this._logs.Text);
        Assert.Contains("already", refused.Error);
        Assert.Empty(refused.Output);
    }

    [Theory]
    [InlineData("enable-user")]
    [InlineData("reset-password")]
    public async Task Command_ShouldFail_WhenEmailIsUnknown(string command)
    {
        CommandRun run = await this.RunAsync(Password, command, "--email", "nobody@example.test");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("The account does not exist.", run.Error);
        Assert.Empty(run.Output);
    }

    [Fact]
    public async Task DisableUser_ShouldRefuseTheLastOwner_UnlessOwnerlessIsAllowed()
    {
        await this.RunAsync(Password, CreateOwner);

        CommandRun refused = await this.RunAsync(null, "disable-user", "--email", "owner@example.test");
        CommandRun allowed = await this.RunAsync(
            null,
            "disable-user", "--email", "owner@example.test", "--allow-ownerless"
        );

        Assert.Equal(1, refused.ExitCode);
        Assert.Contains("last active Owner", refused.Error);
        Assert.Empty(refused.Output);
        Assert.Equal(0, allowed.ExitCode);
    }

    [Theory]
    [InlineData("duplicate email", "An account with this email already exists.")]
    [InlineData("duplicate slug", "A workspace with this slug already exists.")]
    [InlineData("short password", "at least 12 characters")]
    [InlineData("no password", "No password was given")]
    public async Task Commands_ShouldFailWithAMessage(string problem, string message)
    {
        await this.RunAsync(Password, CreateOwner);
        string? password = problem switch
        {
            "short password" => "Vx4-short",
            "no password" => null,
            _ => Password,
        };
        string email = problem == "duplicate email" ? "owner@example.test" : "other@example.test";
        string workspace = problem == "duplicate slug" ? "Platform team" : "Another";

        CommandRun run = await this.RunAsync(
            password,
            "create-owner", "--email", email, "--name", "Other", "--workspace", workspace
        );

        Assert.Equal(1, run.ExitCode);
        Assert.Contains(message, run.Error);
        Assert.Empty(run.Output);
        Assert.DoesNotContain("Vx4-short", run.Error + this._logs.Text);
        Assert.Equal(problem == "duplicate slug", this._logs.Contains("ix_workspaces_slug"));
        this.AssertPasswordNowhere(run);
    }

    [Theory]
    [InlineData("create-owner", "--password", Canary)]
    [InlineData("create-owner", "--password=" + Canary)]
    [InlineData("create-owner", "--email", Canary)]
    [InlineData("create-owner", Canary)]
    [InlineData("add-user", "--email", "a@b.test", "--name", "A", "--workspace", "w", "--role", Canary)]
    [InlineData("add-user", "--email", "a@b.test", "--name", "A", "--workspace", "w", "--role", "1")]
    [InlineData("create-setup-code", Canary)]
    [InlineData("disable-user", "--email", "a@b.test", "--email", Canary)]
    [InlineData("disable-user", "--email", "a@b.test", "--allow-ownerless=" + Canary)]
    [InlineData("disable-user", "--email", "--allow-ownerless")]
    [InlineData("add-member", "--email", "a@b.test", "--workspace", "w")]
    [InlineData("add-member", "--email", "a@b.test", "--workspace", "w", "--role", Canary)]
    [InlineData("change-role", "--email", "a@b.test", "--workspace", "w", "--role", "1")]
    [InlineData("remove-member", "--email", "a@b.test")]
    [InlineData("enable-user")]
    [InlineData("reset-password")]
    [InlineData("reset-password", "--email", "a@b.test", "--password", Canary)]
    [InlineData(Canary)]
    public async Task Commands_ShouldPrintUsageWithoutValues_WhenArgumentsAreWrong(params string[] arguments)
    {
        CommandRun run = await this.RunAsync(Password, arguments);

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("Usage:", run.Error);
        Assert.Empty(run.Output);
        Assert.DoesNotContain(Canary, run.Error + this._logs.Text);
    }

    [Fact]
    public async Task Command_ShouldPrintTheSettingThatIsInvalid()
    {
        this._app!.Configuration["Authentication:Password:RequiredLength"] = "4";

        CommandRun run = await this.RunAsync(Password, CreateOwner);

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Authentication:Password:RequiredLength", run.Error);
        Assert.DoesNotContain("The command failed with", run.Error);
        this.AssertPasswordNowhere(run);
    }

    [Theory]
    [InlineData(Password, true)]
    [InlineData("something else entirely", false)]
    public async Task CreateOwner_ShouldAskTwiceWithoutEcho_WhenInputIsATerminal(string repeated, bool matches)
    {
        var keys = new Queue<ConsoleKeyInfo>(Keys(Password + "x\b\r" + repeated + "\r"));
        using var output = new StringWriter();
        using var error = new StringWriter();
        var console = new CommandConsole(TextReader.Null, output, error, false, keys.Dequeue);

        int exitCode = await OperatorCommands.RunAsync(this._app!.Services, CreateOwner, console, Token);

        Assert.Equal(matches ? 0 : 1, exitCode);
        Assert.Equal(matches, await this.CanSignInAsync("owner@example.test"));
        Assert.Contains("Repeat password:", error.ToString());
        this.AssertPasswordNowhere(new CommandRun(exitCode, output.ToString(), error.ToString()));
    }

    private static IEnumerable<ConsoleKeyInfo> Keys(string typed) =>
        typed.Select(character => new ConsoleKeyInfo(
            character,
            character switch
            {
                '\r' => ConsoleKey.Enter,
                '\b' => ConsoleKey.Backspace,
                _ => ConsoleKey.NoName,
            },
            false,
            false,
            false
        ));

    private async Task<CommandRun> RunAsync(string? password, params string[] arguments)
    {
        using var input = new StringReader(password is null ? string.Empty : password + "\nsecond line\n");
        using var output = new StringWriter();
        using var error = new StringWriter();
        var console = new CommandConsole(input, output, error, true, () => throw new InvalidOperationException());

        int exitCode = await OperatorCommands.RunAsync(this._app!.Services, arguments, console, Token);

        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    private async Task<bool> CanSignInAsync(string email)
    {
        await using ServiceProvider api = new ServiceCollection()
            .AddPersistence()
            .AddAccountAccess()
            .Configure<PersistenceOptions>(options => options.ConnectionString = this._database!.ConnectionString)
            .BuildServiceProvider();
        await using AsyncServiceScope scope = api.CreateAsyncScope();
        Result<VerifiedCredentials> result = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .VerifyCredentialsAsync(email, Password, null, null, Token);

        return result.Value is VerifiedCredentials;
    }

    private void AssertPasswordNowhere(params CommandRun[] runs)
    {
        Assert.All(runs, run => Assert.DoesNotContain(Password, run.Output + run.Error));
        Assert.DoesNotContain(Password, this._logs.Text);
    }

    private sealed record CommandRun(int ExitCode, string Output, string Error);
}
