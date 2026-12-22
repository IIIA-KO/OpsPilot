using OpsPilot.Api.Authentication;
using OpsPilot.Api.Extensions;
using OpsPilot.Api.RateLimiting;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder
    .ConfigureBasicServices()
    .ConfigureLogging()
    .ConfigureAuthentication()
    .ConfigureRateLimiting()
    .ConfigureInvestigations();

WebApplication app = builder.Build();

app.ConfigureMiddleware();

await app.RunAsync();
