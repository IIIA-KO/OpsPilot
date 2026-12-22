using OpsPilot.Worker;
using OpsPilot.Worker.Extensions;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.ConfigureWorker();

await using WebApplication app = builder.Build();

if (args is [MigrateCommand.Name, ..])
{
    return await MigrateCommand.RunAsync(app.Services, CancellationToken.None);
}

app.MapDefaultEndpoints();

await app.RunAsync();

return 0;
