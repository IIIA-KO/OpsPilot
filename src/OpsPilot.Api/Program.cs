using OpsPilot.Api.Authentication;
using OpsPilot.Api.Extensions;
using OpsPilot.Api.Middleware;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Hosting.Logging;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder
    .ConfigureBasicServices()
    .ConfigureLogging()
    .ConfigureReverseProxy()
    .ConfigureAuthentication()
    .ConfigureRateLimiting()
    .ConfigureInvestigations()
    .ConfigureIntegrations()
    .ConfigureAIProviders();

WebApplication app = builder.Build();

app.ConfigureMiddleware();

await app.RunAsync();
