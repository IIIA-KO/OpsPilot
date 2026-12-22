using System.Net.Http.Json;
using System.Text.Json;

namespace OpsPilot.Api.Tests.Infrastructure;

internal static class ApiJson
{
    public static readonly DateTimeOffset To = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);

    public static object CreateRequest(
        string title = "High API latency",
        DateTimeOffset? from = null,
        DateTimeOffset? to = null
    ) => new { title, description = "Investigate increased response times.", timeRange = new { from = from ?? To.AddHours(-1), to = to ?? To } };

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, Guid workspaceId, object? request = null) =>
        client.PostAsJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/investigations",
            request ?? CreateRequest(),
            TestContext.Current.CancellationToken
        );

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    public static async Task<Guid> CreateIdAsync(HttpClient client, Guid workspaceId, object? request = null)
    {
        using HttpResponseMessage response = await CreateAsync(client, workspaceId, request);
        return (await ReadAsync(response)).GetProperty("id").GetGuid();
    }
}
