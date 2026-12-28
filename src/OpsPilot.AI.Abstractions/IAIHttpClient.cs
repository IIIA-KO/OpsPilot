using System.Text.Json;
using OpsPilot.Domain;

namespace OpsPilot.AI.Abstractions;

public interface IAIHttpClient
{
    Task<Result<JsonDocument>> PostJsonAsync(
        Uri address,
        IReadOnlyDictionary<string, string> headers,
        string body,
        TimeSpan timeout,
        CancellationToken cancellationToken
    );
}
