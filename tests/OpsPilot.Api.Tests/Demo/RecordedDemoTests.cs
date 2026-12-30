using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Tests.Demo;

public sealed class RecordedDemoTests
{
    private static readonly Dictionary<string, string?> Recorded = new() { ["Demo:Mode"] = "Recorded" };

    [Fact]
    public async Task GetDemo_ShouldListTheRecordings_WithoutTheSampleSystem()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(Recorded);
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage response = await browser.GetAsync(factory.DemoPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement demo = await ApiJson.ReadAsync(response);
        IReadOnlyList<DemoRecording> recordings = factory.Services.GetRequiredService<IDemoRecordings>().List;
        Assert.Equal("Recorded", demo.GetProperty("mode").GetString());
        Assert.Equal(JsonValueKind.Null, demo.GetProperty("run").ValueKind);
        Assert.NotEmpty(recordings);
        Assert.Equal(
            recordings.Select(x => (x.Incident.Id, x.InvestigationId, x.Model)),
            demo.GetProperty("incidents").EnumerateArray().Select(x => (
                x.GetProperty("id").GetString()!,
                x.GetProperty("recording").GetProperty("investigationId").GetGuid(),
                x.GetProperty("recording").GetProperty("model").GetString()!))
        );
        Assert.Empty(factory.Telemetry.Requests);
    }

    [Fact]
    public async Task EveryRecording_ShouldOpenWithItsEvidenceAnalysisAndDocument()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(Recorded);
        using Browser browser = await factory.VisitorAsync();

        foreach (DemoRecording recording in factory.Services.GetRequiredService<IDemoRecordings>().List)
        {
            string path = $"/api/v1/workspaces/{factory.WorkspaceId}/investigations/{recording.InvestigationId}";
            using HttpResponseMessage investigation = await browser.GetAsync(path);
            using HttpResponseMessage evidence = await browser.GetAsync($"{path}/evidence");
            using HttpResponseMessage results = await browser.GetAsync($"{path}/results");
            using HttpResponseMessage document = await browser.GetAsync($"{path}/rca-document");

            Assert.All(
                new[] { investigation, evidence, results, document },
                response => Assert.True(
                    response.StatusCode == HttpStatusCode.OK,
                    $"{response.RequestMessage!.RequestUri} answered {(int)response.StatusCode}"
                )
            );
            Assert.Equal("completed", (await ApiJson.ReadAsync(investigation)).GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task Writes_ShouldAllBeRefused_ExceptSigningInAndOut()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(Recorded);
        using Browser browser = await factory.VisitorAsync();
        (string Method, string Route, string? Name)[] writes =
        [
            .. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>()
                .Where(x => x.RoutePattern.RawText!.TrimStart('/').StartsWith("api/v1", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => x.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                    .Where(method => !HttpMethods.IsGet(method))
                    .Select(method => (method, x.RoutePattern.RawText!, x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName))),
        ];

        Assert.True(writes.Length > 20);
        Assert.DoesNotContain(writes, x => x.Name is "StartDemoIncident" or "InvestigateDemoRun");
        foreach ((string method, string route, _) in writes.Where(x => x.Name is not ("DemoSignIn" or "Logout")))
        {
            string path = "/" + System.Text.RegularExpressions.Regex.Replace(
                route.TrimStart('/'),
                @"\{[^}]+\}",
                _ => factory.WorkspaceId.ToString()
            );
            using HttpResponseMessage response = await browser.SendAsync(new HttpMethod(method), path, new { }, browser.Token);

            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {route} answered {(int)response.StatusCode}");
        }

        using HttpResponseMessage logout = await browser.PostAsync("/api/v1/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }
}
