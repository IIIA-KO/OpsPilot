using System.Text.Json;
using OpsPilot.Domain;

namespace OpsPilot.Integrations.Abstractions;

public interface IIntegrationHttpClient
{
    Task<Result<JsonDocument>> GetJsonAsync(
        IntegrationConnection connection,
        string path,
        IReadOnlyDictionary<string, string> query,
        CancellationToken cancellationToken
    );
}
