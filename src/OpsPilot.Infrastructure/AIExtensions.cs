using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.Analysis;
using OpsPilot.Infrastructure.AI;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure;

public static class AIExtensions
{
    extension(IServiceCollection services)
    {
        // Keyed, so that the addresses allowed for integrations never apply to AI providers, and the other way around.
        public IServiceCollection AddAIAccess(Func<IAIHttpClient, AIProviderSettings, IAIProvider> create)
        {
            ArgumentNullException.ThrowIfNull(create);

            services.AddOptions<AILimits>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(AILimits.SectionName).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{AILimits.SectionName} has a limit outside its allowed range. See CONFIGURATION.md section 9."
                )
                .ValidateOnStart();
            services.AddOptions<EndpointOptions>(EndpointOptions.AISection)
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(EndpointOptions.AISection).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{EndpointOptions.AISection} needs CIDR ranges in AllowedNetworks and host names in AllowedHosts."
                )
                .ValidateOnStart();

            services.TryAddSingleton(provider => provider.GetRequiredService<IOptions<AILimits>>().Value);
            services.TryAddKeyedSingleton<IAddressPolicy>(
                EndpointOptions.AISection,
                (provider, _) => new AddressPolicy(AIEndpoints(provider))
            );
            services.TryAddSingleton<IAIEndpointPolicy>(provider => new AIEndpointPolicy(AIEndpoints(provider)));
            services.TryAddSingleton<IHostResolver, HostResolver>();
            services.TryAddSingleton<IAIHttpClient>(provider => new AIHttpClient(
                provider.GetRequiredKeyedService<IAddressPolicy>(EndpointOptions.AISection),
                provider.GetRequiredService<IHostResolver>(),
                provider.GetRequiredService<AILimits>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<AIHttpClient>>()
            ));
            services.TryAddSingleton<IAIProviderFactory>(provider => new AIProviderFactory(
                create,
                provider.GetRequiredService<IAIHttpClient>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<LoggingAIProvider>>()
            ));
            services.TryAddSingleton<AnalysisSlots>();
            services.TryAddSingleton<AIProviderConnector>();

            return services;
        }
    }

    private static EndpointOptions AIEndpoints(IServiceProvider provider) =>
        provider.GetRequiredService<IOptionsMonitor<EndpointOptions>>().Get(EndpointOptions.AISection);
}
