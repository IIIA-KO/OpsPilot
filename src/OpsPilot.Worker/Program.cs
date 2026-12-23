using Microsoft.Extensions.Logging.Abstractions;
using OpsPilot.Worker;
using OpsPilot.Worker.Commands;
using OpsPilot.Worker.Extensions;

bool isOperatorCommand = OperatorCommands.IsCommand(args) && args[0] != MigrateCommand.Name;

// Command arguments are not configuration: the builder would read them as settings and can quote them in its errors.
WebApplicationBuilder builder = WebApplication.CreateBuilder(isOperatorCommand ? [] : args);

builder.ConfigureWorker();
if (isOperatorCommand)
{
    // A command's output is its result; log lines would mix into it.
    builder.Services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
}

await using WebApplication app = builder.Build();

if (isOperatorCommand)
{
    return await OperatorCommands.RunAsync(app.Services, args, CommandConsole.System(), CancellationToken.None);
}

if (args is [MigrateCommand.Name, ..])
{
    return await MigrateCommand.RunAsync(app.Services, CancellationToken.None);
}

app.MapDefaultEndpoints();

await app.RunAsync();

return 0;
