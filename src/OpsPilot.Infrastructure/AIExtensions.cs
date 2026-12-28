using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.Infrastructure.AI;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure;

public static class AIExtensions
{
    extension(IServiceCollection services)
    {
        // Keyed, so that the addresses allowed for integrations never apply to the AI provider, and the other way around.
        public IServiceCollection AddAIAccess(Func<IAIHttpClient, AIProviderOptions, IAIProvider> create)
        {
            ArgumentNullException.ThrowIfNull(create);

            services.AddOptions<EndpointOptions>(EndpointOptions.AISection)
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(EndpointOptions.AISection).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{EndpointOptions.AISection} needs CIDR ranges in AllowedNetworks and host names in AllowedHosts."
                )
                .ValidateOnStart();
            services.AddOptions<AIProviderOptions>()
                .Validate<IOptionsMonitor<EndpointOptions>>(
                    (options, endpoints) => options.BaseUri is not { } uri
                        || uri.Scheme == Uri.UriSchemeHttps
                        || Names(endpoints.Get(EndpointOptions.AISection), uri),
                    $"{AIProviderOptions.SectionName}:BaseUrl may use http only for an address that {EndpointOptions.AISection} names, because it would carry evidence unencrypted."
                );

            services.TryAddKeyedSingleton<IAddressPolicy>(EndpointOptions.AISection, (provider, _) => new AddressPolicy(
                provider.GetRequiredService<IOptionsMonitor<EndpointOptions>>().Get(EndpointOptions.AISection)
            ));
            services.TryAddSingleton<IHostResolver, HostResolver>();
            services.TryAddSingleton<IAIHttpClient>(provider => new AIHttpClient(
                provider.GetRequiredKeyedService<IAddressPolicy>(EndpointOptions.AISection),
                provider.GetRequiredService<IHostResolver>(),
                provider.GetRequiredService<AIProviderOptions>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<AIHttpClient>>()
            ));
            services.TryAddSingleton<IAIProvider>(provider => new LoggingAIProvider(
                create(provider.GetRequiredService<IAIHttpClient>(), provider.GetRequiredService<AIProviderOptions>()),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<LoggingAIProvider>>()
            ));

            return services;
        }
    }

    private static bool Names(EndpointOptions endpoints, Uri uri) =>
        IPAddress.TryParse(uri.IdnHost, out IPAddress? address)
            ? endpoints.AllowedNetworks.Any(x => IPNetwork.TryParse(x, out IPNetwork network) && network.Contains(address))
            : endpoints.AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase);
}
