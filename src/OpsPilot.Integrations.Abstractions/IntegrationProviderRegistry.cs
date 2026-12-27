using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Integrations.Abstractions;

public sealed class IntegrationProviderRegistry
{
    private readonly Dictionary<IntegrationProviderType, IIntegrationProvider> _providers;

    public IntegrationProviderRegistry(IEnumerable<IIntegrationProvider> providers)
    {
        this._providers = providers.ToDictionary(x => x.ProviderType);
    }

    // The type parameter is the capability: IMetricsProvider, ILogsProvider or IIntegrationProvider.
    public Result<TProvider> Get<TProvider>(IntegrationProviderType providerType)
        where TProvider : class, IIntegrationProvider
    {
        return this._providers.GetValueOrDefault(providerType) is TProvider provider
            ? provider
            : ProviderErrors.UnsupportedCapability;
    }
}
