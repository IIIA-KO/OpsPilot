using System.Data.Common;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Worker.Commands;

internal static class OperatorCommands
{
    public const int Succeeded = 0;
    public const int Failed = 1;
    public const int Misused = 2;

    private const string CreateOwner = "create-owner";
    private const string CreateSetupCode = "create-setup-code";
    private const string AddUser = "add-user";
    private const string AddMember = "add-member";
    private const string ChangeRole = "change-role";
    private const string RemoveMember = "remove-member";
    private const string DisableUser = "disable-user";
    private const string EnableUser = "enable-user";
    private const string ResetPassword = "reset-password";
    private const string PrepareDemo = "prepare-demo";
    private const string SetDemoAI = "set-demo-ai";
    private const string RecordDemo = "record-demo";
    private const string UndefinedTable = "42P01";
    private const string UndefinedColumn = "42703";

    private const string Usage = """
        Usage:
          migrate
          create-setup-code
          create-owner --email <email> --name <name> --workspace <name> [--slug <slug>]
          add-user --email <email> --name <name> --workspace <slug> --role <Owner|Admin|Member|Viewer>
          add-member --email <email> --workspace <slug> --role <Owner|Admin|Member|Viewer>
          change-role --email <email> --workspace <slug> --role <Owner|Admin|Member|Viewer>
          remove-member --email <email> --workspace <slug>
          disable-user --email <email> [--allow-ownerless]
          enable-user --email <email>
          reset-password --email <email>
          prepare-demo
          set-demo-ai --type <OpenAICompatible|Anthropic> --model <model> [--base-url <url>]
          record-demo --incident <id>
        record-demo writes the newest investigation of a live demo's incident to standard output.
        set-demo-ai asks for the API key, or reads it from redirected standard input; it may be empty.
        The password is asked for, or read as one line from standard input when it is redirected.
        """;

    // A first argument that is neither an option nor a key=value setting is meant as a command.
    public static bool IsCommand(string[] args) =>
        args is [{ Length: > 0 } first, ..] && first[0] is not ('-' or '/') && !first.Contains('=');

    public static async Task<int> RunAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return args switch
            {
                [CreateOwner, .. string[] rest] => await CreateOwnerAsync(services, rest, console, cancellationToken),
                [CreateSetupCode] => await CreateSetupCodeAsync(services, console, cancellationToken),
                [AddUser, .. string[] rest] => await AddUserAsync(services, rest, console, cancellationToken),
                [AddMember, .. string[] rest] => await AddMemberAsync(services, rest, console, cancellationToken),
                [ChangeRole, .. string[] rest] => await ChangeRoleAsync(services, rest, console, cancellationToken),
                [RemoveMember, .. string[] rest] => await RemoveMemberAsync(services, rest, console, cancellationToken),
                [DisableUser, .. string[] rest] => await DisableUserAsync(services, rest, console, cancellationToken),
                [EnableUser, .. string[] rest] => await EnableUserAsync(services, rest, console, cancellationToken),
                [ResetPassword, .. string[] rest] => await ResetPasswordAsync(services, rest, console, cancellationToken),
                [PrepareDemo] => await PrepareDemoAsync(services, console, cancellationToken),
                [RecordDemo, .. string[] rest] => await RecordDemoAsync(services, rest, console, cancellationToken),
                [SetDemoAI, .. string[] rest] => await SetDemoAIAsync(services, rest, console, cancellationToken),
                _ => await MisusedAsync(console),
            };
        }
        catch (OptionsValidationException exception)
        {
            // Our own messages, which name settings and hold no values.
            foreach (string failure in exception.Failures)
            {
                console.Error.WriteLine(failure);
            }

            return Failed;
        }
        catch (Exception exception)
        {
            // No message or stack trace, as in MigrateCommand: they can hold parts of the connection string or of rows.
            string? sqlState = SqlState(exception);
            console.Error.WriteLine(sqlState is UndefinedTable or UndefinedColumn
                ? "The database schema is missing or out of date. Apply the migrations first."
                : $"The command failed with {exception.GetType().Name}{(sqlState is null ? string.Empty : $" (SQLSTATE {sqlState})")}.");

            return Failed;
        }
    }

    private static async Task<int> CreateOwnerAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "name", "workspace"], ["slug"], []) is not { } options)
        {
            return await MisusedAsync(console);
        }

        if (await console.ReadPasswordAsync(cancellationToken) is not { } password)
        {
            return Failed;
        }

        var owner = new NewOwner(
            options["email"],
            options["name"],
            password,
            options["workspace"],
            options.GetValueOrDefault("slug")
        );
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result<ProvisionedAccount> result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .CreateOwnerAsync(owner, cancellationToken);

        return result switch
        {
            ProvisionedAccount account => await SucceededAsync(
                console,
                $"Created the account and the workspace '{account.WorkspaceSlug}' with the account as Owner."
            ),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> CreateSetupCodeAsync(
        IServiceProvider services,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result<IssuedSetupCode> result = await scope.ServiceProvider.GetRequiredService<ISetupCodeIssuer>()
            .CreateAsync(cancellationToken);

        return result switch
        {
            IssuedSetupCode issued => await SucceededAsync(
                console,
                $"""
                Setup code: {issued.Code}
                Open OpsPilot in a browser and enter it. It works once, until {issued.ExpiresAt:yyyy-MM-dd HH:mm} UTC.
                """
            ),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> AddUserAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "name", "workspace", "role"], [], []) is not { } options
            || ParseRole(options["role"]) is not { } role)
        {
            return await MisusedAsync(console);
        }

        if (await console.ReadPasswordAsync(cancellationToken) is not { } password)
        {
            return Failed;
        }

        var member = new NewMember(
            options["email"],
            options["name"],
            password,
            options["workspace"],
            role
        );
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result<ProvisionedAccount> result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .AddUserAsync(member, cancellationToken);

        return result switch
        {
            ProvisionedAccount account => await SucceededAsync(
                console,
                $"Created the account in the workspace '{account.WorkspaceSlug}' as {member.Role}."
            ),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> AddMemberAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "workspace", "role"], [], []) is not { } options
            || ParseRole(options["role"]) is not { } role)
        {
            return await MisusedAsync(console);
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .AddMemberAsync(options["email"], options["workspace"], role, cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, $"Added the account to the workspace as {role}."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> ChangeRoleAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "workspace", "role"], [], []) is not { } options
            || ParseRole(options["role"]) is not { } role)
        {
            return await MisusedAsync(console);
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .ChangeRoleAsync(options["email"], options["workspace"], role, cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, $"The account's role in the workspace is {role}."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> RemoveMemberAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "workspace"], [], []) is not { } options)
        {
            return await MisusedAsync(console);
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .RemoveMemberAsync(options["email"], options["workspace"], cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, "Removed the account from the workspace. The account still exists."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> DisableUserAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email"], [], ["allow-ownerless"]) is not { } options)
        {
            return await MisusedAsync(console);
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .DisableAsync(options["email"], options.ContainsKey("allow-ownerless"), cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, "The account is disabled and its sessions are deleted."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> EnableUserAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email"], [], []) is not { } options)
        {
            return await MisusedAsync(console);
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .EnableAsync(options["email"], cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, "The account is enabled and can sign in with its old password."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> ResetPasswordAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email"], [], []) is not { } options)
        {
            return await MisusedAsync(console);
        }

        if (await console.ReadPasswordAsync(cancellationToken) is not { } password)
        {
            return Failed;
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        Result result = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
            .ResetPasswordAsync(options["email"], password, cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(
                console,
                "The password is changed and the account's sessions are deleted. A disabled account stays disabled."
            ),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> PrepareDemoAsync(
        IServiceProvider services,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        Result result = await DemoCommands.PrepareAsync(services, cancellationToken);

        return result switch
        {
            Success => await SucceededAsync(console, "The demo is prepared. A live demo also needs set-demo-ai."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> SetDemoAIAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["type", "model"], ["base-url"], []) is not { } options
            || ParseName<AIProviderKind>(options["type"]) is not { } kind)
        {
            return await MisusedAsync(console);
        }

        string apiKey = await console.ReadSecretAsync("API key (empty for none): ", cancellationToken);
        Result result = await DemoCommands.SetAIAsync(
            services,
            kind,
            options["model"],
            options.GetValueOrDefault("base-url"),
            apiKey,
            cancellationToken
        );

        return result switch
        {
            Success => await SucceededAsync(console, "The demo's AI provider is set and AI analysis is enabled."),
            Error error => await FailedAsync(console, error),
        };
    }

    private static async Task<int> RecordDemoAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["incident"], [], []) is not { } options)
        {
            return await MisusedAsync(console);
        }

        Result<string> result = await DemoCommands.RecordAsync(services, options["incident"], cancellationToken);

        return result switch
        {
            string recording => await SucceededAsync(console, recording),
            Error error => await FailedAsync(console, error),
        };
    }

    // Enum.TryParse alone would also accept numbers.
    private static WorkspaceRole? ParseRole(string value) => ParseName<WorkspaceRole>(value);

    private static TEnum? ParseName<TEnum>(string value)
        where TEnum : struct, Enum =>
        Enum.GetNames<TEnum>().Contains(value, StringComparer.OrdinalIgnoreCase)
            ? Enum.Parse<TEnum>(value, ignoreCase: true)
            : null;

    private static async Task<int> SucceededAsync(CommandConsole console, string message)
    {
        await console.Output.WriteLineAsync(message);

        return Succeeded;
    }

    private static async Task<int> FailedAsync(CommandConsole console, Error error)
    {
        IReadOnlyList<Error> errors = error is ValidationError validation ? validation.Errors : [error];
        foreach (Error item in errors)
        {
            await console.Error.WriteLineAsync(item.Description);
        }

        return Failed;
    }

    private static async Task<int> MisusedAsync(CommandConsole console)
    {
        await console.Error.WriteLineAsync(Usage);

        return Misused;
    }

    private static string? SqlState(Exception? exception) =>
        exception switch
        {
            null => null,
            DbException { SqlState: { } sqlState } => sqlState,
            _ => SqlState(exception.InnerException),
        };
}
