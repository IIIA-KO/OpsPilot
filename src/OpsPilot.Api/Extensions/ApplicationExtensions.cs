using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.Logging;
using OpsPilot.Api.Middleware;
using OpsPilot.Api.OpenApi;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.GetInvestigation;
using OpsPilot.Application.Investigations.ListInvestigations;
using OpsPilot.Application.Security;
using OpsPilot.Infrastructure.Investigations;
using Scalar.AspNetCore;
using Serilog;

namespace OpsPilot.Api.Extensions;

internal static class ApplicationExtensions
{
    private const string RedactionPatternsKey = "Security:Redaction:AdditionalPatterns";

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureBasicServices()
        {
            builder.Services.Configure<KestrelServerOptions>(builder.Configuration.GetSection("Kestrel"));
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddApiProblemDetails();
            builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
            builder.Services.AddOpenApi(options => options.AddDocumentTransformer<DevelopmentAuthenticationTransformer>());
            builder.Services.AddSingleton(TimeProvider.System);

            builder.AddDefaultHealthChecks();

            return builder;
        }

        public WebApplicationBuilder ConfigureLogging()
        {
            builder.Services.AddSingleton(services => CreateRedactor(services.GetRequiredService<IConfiguration>()));
            builder.Services.AddSerilog((services, configuration) =>
                configuration.WriteRedactedJson(services.GetRequiredService<SensitiveDataRedactor>(), Console.Out));

            return builder;
        }

        public WebApplicationBuilder ConfigureInvestigations()
        {
            builder.Services
                .AddOptions<InvestigationOptions>()
                .BindConfiguration(InvestigationOptions.SectionName)
                .Validate(
                    options => options.MaximumTimeRangeHours > 0
                        && options.MaximumSearchLength > 0
                        && options.MaximumPage > 0
                        && options.DefaultPageSize >= 1
                        && options.DefaultPageSize <= options.MaximumPageSize,
                    $"{InvestigationOptions.SectionName} needs positive limits (MaximumTimeRangeHours, MaximumSearchLength, MaximumPage) and a DefaultPageSize between 1 and MaximumPageSize."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services =>
                services.GetRequiredService<IOptions<InvestigationOptions>>().Value);

            builder.Services.AddSingleton<IInvestigationRepository, InMemoryInvestigationRepository>();
            builder.Services.AddScoped<WorkspaceAuthorization>();
            builder.Services.AddScoped<CreateInvestigationHandler>();
            builder.Services.AddScoped<GetInvestigationHandler>();
            builder.Services.AddScoped<ListInvestigationsHandler>();

            builder.Services.AddEndpoints(typeof(ApplicationExtensions).Assembly);

            return builder;
        }
    }

    private static SensitiveDataRedactor CreateRedactor(IConfiguration configuration)
    {
        string[] patterns = configuration.GetSection(RedactionPatternsKey).Get<string[]>() ?? [];

        try
        {
            return new SensitiveDataRedactor(patterns);
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException($"{RedactionPatternsKey} contains an invalid regular expression.");
        }
    }

    extension(WebApplication app)
    {
        public void ConfigureMiddleware()
        {
            app.UseSecurityHeaders();
            app.UseExceptionHandler();
            app.UseStatusCodePages();
            app.UseSerilogRequestLogging();

            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.MapScalarApiReference();
            }

            app.MapDefaultEndpoints();
            app.MapEndpoints(app.MapGroup("api/v1").RequireAuthorization());
        }
    }
}
