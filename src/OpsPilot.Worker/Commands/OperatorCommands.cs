using System.Data.Common;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Worker.Commands;

internal static class OperatorCommands
{
    public const int Succeeded = 0;
    public const int Failed = 1;
    public const int Misused = 2;

    private const string CreateOwner = "create-owner";
    private const string AddUser = "add-user";
    private const string DisableUser = "disable-user";
    private const string EnableUser = "enable-user";
    private const string ResetPassword = "reset-password";
    private const string UndefinedTable = "42P01";
    private const string UndefinedColumn = "42703";

    private const string Usage = """
        Usage:
          migrate
          create-owner --email <email> --name <name> --workspace <name> [--slug <slug>]
          add-user --email <email> --name <name> --workspace <slug> --role <Owner|Admin|Member|Viewer>
          disable-user --email <email> [--allow-ownerless]
          enable-user --email <email>
          reset-password --email <email>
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
                [AddUser, .. string[] rest] => await AddUserAsync(services, rest, console, cancellationToken),
                [DisableUser, .. string[] rest] => await DisableUserAsync(services, rest, console, cancellationToken),
                [EnableUser, .. string[] rest] => await EnableUserAsync(services, rest, console, cancellationToken),
                [ResetPassword, .. string[] rest] => await ResetPasswordAsync(services, rest, console, cancellationToken),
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

    private static async Task<int> AddUserAsync(
        IServiceProvider services,
        string[] args,
        CommandConsole console,
        CancellationToken cancellationToken
    )
    {
        if (CommandOptions.Parse(args, ["email", "name", "workspace", "role"], [], []) is not { } options
            || !Enum.GetNames<WorkspaceRole>().Contains(options["role"], StringComparer.OrdinalIgnoreCase))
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
            Enum.Parse<WorkspaceRole>(options["role"], ignoreCase: true)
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
