using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ChangeAvailability;
using OpsPilot.Application.Integrations.CreateIntegration;
using OpsPilot.Application.Integrations.DeleteIntegration;
using OpsPilot.Application.Integrations.GetIntegration;
using OpsPilot.Application.Integrations.ListIntegrations;
using OpsPilot.Application.Integrations.ReplaceCredentials;
using OpsPilot.Application.Integrations.TestIntegration;
using OpsPilot.Application.Integrations.UpdateIntegration;
using OpsPilot.Infrastructure;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Integrations.Loki;
using OpsPilot.Integrations.Prometheus;

namespace OpsPilot.Api.Extensions;

internal static class IntegrationExtensions
{
    private const string SecretsPath = "/run/secrets";

    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureIntegrations()
        {
            // Docker mounts each secret as a file; its name is the setting, with "__" between the sections.
            builder.Configuration.AddKeyPerFile(SecretsPath, optional: true);

            builder.Services.AddIntegrationAccess();
            builder.Services.AddSingleton<IIntegrationProvider, PrometheusProvider>();
            builder.Services.AddSingleton<IIntegrationProvider, LokiProvider>();

            builder.Services.AddScoped<IntegrationValidator>();
            builder.Services.AddScoped<IntegrationChanges>();
            builder.Services.AddScoped<ListIntegrationsHandler>();
            builder.Services.AddScoped<GetIntegrationHandler>();
            builder.Services.AddScoped<CreateIntegrationHandler>();
            builder.Services.AddScoped<UpdateIntegrationHandler>();
            builder.Services.AddScoped<ReplaceCredentialsHandler>();
            builder.Services.AddScoped<ChangeAvailabilityHandler>();
            builder.Services.AddScoped<DeleteIntegrationHandler>();
            builder.Services.AddScoped<TestIntegrationHandler>();

            return builder;
        }
    }
}
