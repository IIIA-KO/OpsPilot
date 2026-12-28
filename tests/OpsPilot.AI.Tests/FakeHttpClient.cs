using System.Text.Json;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.AI.Tests;

internal sealed class FakeHttpClient : IAIHttpClient
{
    public string Answer { get; set; } = "{}";

    public Error? Failure { get; set; }

    public Uri? Address { get; private set; }

    public IReadOnlyDictionary<string, string> Headers { get; private set; } = new Dictionary<string, string>();

    public JsonElement Body { get; private set; }

    public Task<Result<JsonDocument>> PostJsonAsync(
        Uri address,
        IReadOnlyDictionary<string, string> headers,
        string body,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        this.Address = address;
        this.Headers = headers;
        this.Body = JsonElement.Parse(body);

        return Task.FromResult<Result<JsonDocument>>(
            this.Failure is { } error ? error : JsonDocument.Parse(this.Answer)
        );
    }
}
