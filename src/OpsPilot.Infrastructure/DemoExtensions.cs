using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Demo;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure;

public static class DemoExtensions
{
    private const string RegistrationSetting = "Authentication:RegistrationEnabled";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddDemo()
        {
            const string Section = DemoOptions.SectionName;

            services.AddOptions<DemoOptions>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(Section).Bind(options))
                .Validate(
                    options => !options.Enabled || Address(options.IncidentServiceUrl) is not null
                        && Address(options.PrometheusUrl) is not null
                        && Address(options.LokiUrl) is not null,
                    $"{Section}:IncidentServiceUrl, {Section}:PrometheusUrl and {Section}:LokiUrl must be absolute http or https addresses without user names, query or fragment."
                )
                .Validate(options => Enum.IsDefined(options.Mode), $"{Section}:Mode must be Recorded or Live.")
                .Validate(
                    options => !options.Enabled || options.MaximumInvestigationsPerDay is >= 1 and <= 1000
                        && options.KeepInvestigationsHours is >= 1 and <= 24
                        && options.RequestTimeoutSeconds is >= 1 and <= 60,
                    $"{Section}:MaximumInvestigationsPerDay must be between 1 and 1000, {Section}:KeepInvestigationsHours between 1 and 24 and {Section}:RequestTimeoutSeconds between 1 and 60."
                )
                .Validate<IServiceProvider>(
                    (options, provider) => !options.Enabled
                        || provider.GetService<IConfiguration>()?.GetValue<bool>(RegistrationSetting) != true,
                    $"{Section}:Enabled does not work with {RegistrationSetting}: a public demo must not accept registrations."
                )
                .Validate<IServiceProvider>(
                    (options, provider) => !options.Enabled || Values(provider, "AllowedNetworks").Length == 0,
                    $"{Section}:Enabled needs an empty {EndpointOptions.IntegrationSection}:AllowedNetworks."
                )
                .Validate<IServiceProvider>(
                    (options, provider) => !options.Enabled || AllowsOnlyDemoHosts(options, provider),
                    $"{Section}:Enabled allows no host in {EndpointOptions.IntegrationSection}:AllowedHosts except those of {Section}:PrometheusUrl and {Section}:LokiUrl."
                )
                .ValidateOnStart();
            services.TryAddSingleton(provider => provider.GetRequiredService<IOptions<DemoOptions>>().Value);
            services.TryAddScoped<IDemoStore, DemoStore>();
            services.TryAddSingleton<DemoRecordings>();
            services.TryAddSingleton<IDemoRecordings>(provider => provider.GetRequiredService<DemoRecordings>());

            return services;
        }

        public IServiceCollection AddDemoIncidents()
        {
            services.TryAddSingleton<IDemoIncidents, DemoIncidentsClient>();

            return services;
        }

        public IServiceCollection AddDemoPreparation()
        {
            services.TryAddScoped<IDemoAccounts, DemoAccounts>();
            services.TryAddScoped<IDemoRecordingStore, DemoRecordingStore>();

            return services;
        }
    }

    private static string[] Values(IServiceProvider provider, string name) =>
    [
        .. provider.GetService<IConfiguration>()?
            .GetSection($"{EndpointOptions.IntegrationSection}:{name}")
            .GetChildren()
            .Select(x => x.Value)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .OfType<string>() ?? [],
    ];

    private static bool AllowsOnlyDemoHosts(DemoOptions options, IServiceProvider provider)
    {
        string?[] demo = [Address(options.PrometheusUrl)?.Host, Address(options.LokiUrl)?.Host];

        return Values(provider, "AllowedHosts")
            .All(host => demo.Contains(host.TrimEnd('.'), StringComparer.OrdinalIgnoreCase));
    }

    private static Uri? Address(string value) =>
        HttpEndpoint.Create(value, DemoErrors.Unavailable) is HttpEndpoint endpoint ? endpoint.ToUri() : null;
}
