using System.Text.Json;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Infrastructure;

internal static class ApiJson
{
    public static readonly DateTimeOffset To = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);

    public static object CreateRequest(
        string title = "High API latency",
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        Guid? workspaceId = null,
        string? serviceName = null,
        string? impact = null
    ) =>
        new
        {
            title,
            description = "Investigate increased response times.",
            impact,
            timeRange = new { from = from ?? To.AddHours(-1), to = to ?? To },
            integrationIds = new[] { TestIntegrations.IdFor(workspaceId ?? InvestigationApiFactory.WorkspaceOne) },
            context = new { serviceName },
        };

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, Guid workspaceId, object? request = null) =>
        client.PostAsJsonAsync(
            $"/api/v1/workspaces/{workspaceId}/investigations",
            request ?? CreateRequest(workspaceId: workspaceId),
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

    public static Task<HttpResponseMessage> CancelAsync(HttpClient client, Guid workspaceId, Guid investigationId) =>
        client.PostAsync(
            $"/api/v1/workspaces/{workspaceId}/investigations/{investigationId}/cancel",
            null,
            TestContext.Current.CancellationToken
        );

    public static Task<HttpResponseMessage> RetryAsync(HttpClient client, Guid workspaceId, Guid investigationId) =>
        client.PostAsync(
            $"/api/v1/workspaces/{workspaceId}/investigations/{investigationId}/retry",
            null,
            TestContext.Current.CancellationToken
        );

    public static async Task<JsonElement> GetAsync(HttpClient client, Guid workspaceId, Guid investigationId)
    {
        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{workspaceId}/investigations/{investigationId}",
            TestContext.Current.CancellationToken
        );
        response.EnsureSuccessStatusCode();
        return await ReadAsync(response);
    }
}
