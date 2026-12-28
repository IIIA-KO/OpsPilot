using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Infrastructure.Integrations;
using Serilog;

namespace OpsPilot.Api.Tests.Integrations;

public class IntegrationApiFactory : InvestigationApiFactory
{
    protected virtual string? EncryptionKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    protected virtual int PermitLimit => 1000;

    internal CollectingSink Logs { get; } = new();

    public async Task<HttpClient> ManagerAsync(WorkspaceRole role = WorkspaceRole.Admin) =>
        this.ClientFor(await this.AddUserAsync(WorkspaceOne, role));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAddressPolicy, LoopbackPolicy>();
            services.AddKeyedSingleton<IAddressPolicy, LoopbackPolicy>(EndpointOptions.AISection);
            services.AddSerilog(
                configuration => configuration.MinimumLevel.Verbose().WriteTo.Sink(this.Logs),
                preserveStaticLogger: true
            );
        });
    }

    protected override Dictionary<string, string?> Settings()
    {
        Dictionary<string, string?> settings = base.Settings();
        string limit = this.PermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        settings["RateLimiting:IntegrationManagement:PermitLimit"] = limit;
        settings["RateLimiting:IntegrationTest:PermitLimit"] = limit;
        settings["RateLimiting:AIProviderManagement:PermitLimit"] = limit;
        settings["RateLimiting:AIProviderTest:PermitLimit"] = limit;
        settings["RateLimiting:AnalysisRun:PermitLimit"] = limit;
        settings["Security:AiEndpoints:AllowedHosts:0"] = "localhost";
        settings["Security:CredentialEncryption:Key"] = this.EncryptionKey;
        settings["Security:IntegrationEndpoints:AllowedNetworks:0"] = "10.0.0.0/8";

        return settings;
    }

    // The provider stub listens on loopback, which the real policy always blocks.
    private sealed class LoopbackPolicy : IAddressPolicy
    {
        public bool Allows(string host, IPAddress address) => IPAddress.IsLoopback(address);
    }
}

public sealed class LimitedIntegrationApiFactory : IntegrationApiFactory
{
    protected override string? EncryptionKey => null;

    protected override int PermitLimit => 3;

    protected override Dictionary<string, string?> Settings()
    {
        Dictionary<string, string?> settings = base.Settings();
        settings["Integrations:MaximumPerWorkspace"] = "2";
        settings["AiLimits:MaximumProvidersPerWorkspace"] = "1";

        return settings;
    }
}
