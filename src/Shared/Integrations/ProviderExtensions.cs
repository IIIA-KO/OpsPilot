using OpsPilot.Infrastructure;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Integrations.Loki;
using OpsPilot.Integrations.Prometheus;

namespace OpsPilot.Hosting.Integrations;

internal static class ProviderExtensions
{
    private const string SecretsPath = "/run/secrets";

    extension(WebApplicationBuilder builder)
    {
        public void AddProviders()
        {
            // Docker mounts each secret as a file; its name is the setting, with "__" between the sections.
            builder.Configuration.AddKeyPerFile(SecretsPath, optional: true);

            builder.Services.AddIntegrationAccess();
            builder.Services.AddSingleton<IIntegrationProvider, PrometheusProvider>();
            builder.Services.AddSingleton<IIntegrationProvider, LokiProvider>();
        }
    }
}
