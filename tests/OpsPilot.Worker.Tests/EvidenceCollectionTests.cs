using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Integrations;
using OpsPilot.Integrations.Abstractions;
using OpsPilot.Testing;

namespace OpsPilot.Worker.Tests;

public sealed class EvidenceCollectionTests
{
    private const string Token = "sentinel-provider-token";
    private const string Telemetry = "sentinel-telemetry-text";

    private static readonly Guid Prometheus = TestIntegrations.IdFor(TestDatabase.WorkspaceId);

    [Fact]
    public async Task Worker_ShouldCollectMetricsAndLogs()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow.AddMinutes(-1);
        await using var prometheus = new ProviderStub(ProviderStub.Json(
            $$$"""{"status":"success","data":{"resultType":"matrix","result":[{"metric":{"__name__":"http_requests_total","service":"api"},"values":[[{{{now.ToUnixTimeSeconds()}}},"1.5"]]}]}}"""
        ));
        await using var loki = new ProviderStub(ProviderStub.Json(
            $$$"""{"status":"success","data":{"resultType":"streams","result":[{"stream":{"service":"api"},"values":[["{{{now.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)}}}000000","{{{Telemetry}}}"]]}]}}"""
        ));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database);
        Guid lokiId = await AddLokiAsync(database, loki.Address);
        await MoveAsync(database, worker, prometheus.Address);

        Guid id = await database.CreateInvestigationAsync(null, lokiId);
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Analysis.NotEnabled", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Equal(3, await database.CountAsync("SELECT count(*) FROM evidence WHERE evidence_type = 'Metric'"));
        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM evidence WHERE evidence_type = 'Log'"));
        Assert.Equal(3, prometheus.Requests.Count);
        Assert.All(prometheus.Requests, x => Assert.Contains($"Authorization: Bearer {Token}", x, StringComparison.Ordinal));
        Assert.DoesNotContain("Authorization", Assert.Single(loki.Requests), StringComparison.Ordinal);
        Assert.Equal(0, await database.CountAsync($"SELECT count(*) FROM evidence WHERE content::text LIKE '%{Token}%'"));
        Assert.Contains("Evidence query of investigation", worker.Logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, worker.Logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Telemetry, worker.Logs.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Worker_ShouldNotConnectToAnAddressThatTheEndpointPolicyBlocks()
    {
        await using var target = new ProviderStub(ProviderStub.Json("{}"));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, allowLoopback: false);
        await MoveAsync(database, worker, target.Address);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Evidence.NoSourceAvailable", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Empty(target.Requests);
    }

    [Fact]
    public async Task Maintenance_ShouldRemoveEvidenceAfterItsRetentionPeriod()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(
            """{"status":"success","data":{"resultType":"matrix","result":[]}}"""
        ));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database);
        await MoveAsync(database, worker, prometheus.Address);
        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");
        Assert.Equal(3, await database.CountAsync("SELECT count(*) FROM evidence_collections WHERE outcome = 'NoData'"));

        await database.ExecuteAsync("UPDATE investigations SET updated_at = now() - interval '91 days'");

        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM evidence_collections") == 0,
            "the old evidence is removed"
        );
        Assert.Equal("Failed", (await database.InvestigationAsync(id)).Status);
    }

    private static Task<TestWorker> StartAsync(TestDatabase database, bool allowLoopback = true) =>
        TestWorker.StartAsync(
            database,
            extraSettings: new()
            {
                ["Security:CredentialEncryption:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            },
            configureServices: services =>
            {
                services.AddScoped<IInvestigationSteps, InvestigationSteps>();
                if (allowLoopback)
                {
                    services.AddSingleton<IAddressPolicy, LoopbackPolicy>();
                }
            }
        );

    private static async Task MoveAsync(TestDatabase database, TestWorker worker, Uri address)
    {
        string url = address.GetLeftPart(UriPartial.Authority);
        ProtectedCredentials credentials = Assert.IsType<ProtectedCredentials>(
            worker.Services.GetRequiredService<ICredentialProtector>().Protect(
                new CredentialOwner(TestDatabase.WorkspaceId, Prometheus, url),
                IntegrationCredentials.BearerToken(Token)
            ).Value
        );
        await database.ExecuteAsync($"""
            UPDATE integrations SET base_url = '{url}',
                encrypted_credentials = '\x{Convert.ToHexString(credentials.Ciphertext.ToArray())}',
                encryption_key_version = '{credentials.KeyVersion}'
            WHERE id = '{Prometheus}'
            """);
    }

    private static async Task<Guid> AddLokiAsync(TestDatabase database, Uri address)
    {
        var id = Guid.NewGuid();
        await database.ExecuteAsync($$"""
            INSERT INTO integrations (
                id, workspace_id, name, provider_type, base_url, status, configuration, created_at, updated_at)
            VALUES (
                '{{id}}', '{{TestDatabase.WorkspaceId}}', 'Loki', 'Loki', '{{address.GetLeftPart(UriPartial.Authority)}}',
                'Pending', '{"timeoutSeconds": 30, "serviceLabel": "service"}', now(), now())
            """);

        return id;
    }

    // The provider stub listens on loopback, which the real policy always blocks.
    private sealed class LoopbackPolicy : IAddressPolicy
    {
        public bool Allows(string host, IPAddress address) => IPAddress.IsLoopback(address);
    }
}
