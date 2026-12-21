using OpsPilot.Worker.Extensions;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.AddDefaultHealthChecks();

WebApplication app = builder.Build();

app.MapDefaultEndpoints();

await app.RunAsync();
