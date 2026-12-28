using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Integrations;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Infrastructure;

public static class IntegrationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddIntegrationAccess()
        {
            services.AddOptions<IntegrationLimits>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(IntegrationLimits.SectionName).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{IntegrationLimits.SectionName} has a limit outside its allowed range. See CONFIGURATION.md section 12."
                )
                .ValidateOnStart();
            services.AddOptions<EndpointOptions>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(EndpointOptions.IntegrationSection).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{EndpointOptions.IntegrationSection} needs CIDR ranges in AllowedNetworks and host names in AllowedHosts."
                )
                .ValidateOnStart();
            services.AddOptions<CredentialEncryptionOptions>()
                .Configure<IServiceProvider>((options, provider) =>
                    provider.GetService<IConfiguration>()?.GetSection(CredentialEncryptionOptions.SectionName).Bind(options))
                .Validate(
                    options => options.IsValid,
                    $"{CredentialEncryptionOptions.SectionName} needs keys of 32 random bytes in Base64 and different versions made of letters and digits."
                )
                .ValidateOnStart();

            services.TryAddSingleton(provider => provider.GetRequiredService<IOptions<IntegrationLimits>>().Value);
            services.TryAddSingleton(provider =>
                new AddressPolicy(provider.GetRequiredService<IOptions<EndpointOptions>>().Value));
            services.TryAddSingleton<IAddressPolicy>(provider => provider.GetRequiredService<AddressPolicy>());
            services.TryAddSingleton<IEndpointPolicy>(provider => provider.GetRequiredService<AddressPolicy>());
            services.TryAddSingleton<IHostResolver, HostResolver>();
            services.TryAddSingleton<CredentialProtector>();
            services.TryAddSingleton<ICredentialProtector>(provider => provider.GetRequiredService<CredentialProtector>());
            services.TryAddSingleton<IApiKeyProtector>(provider => provider.GetRequiredService<CredentialProtector>());
            services.TryAddSingleton<IIntegrationHttpClient, IntegrationHttpClient>();
            services.TryAddSingleton<IntegrationProviderRegistry>();
            services.TryAddSingleton<IntegrationConnector>();

            return services;
        }
    }
}
