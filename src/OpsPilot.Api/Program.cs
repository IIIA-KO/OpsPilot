using OpsPilot.Api.Extensions;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder
    .ConfigureBasicServices()
    .ConfigureLogging();

WebApplication app = builder.Build();

app.ConfigureMiddleware();

await app.RunAsync();
