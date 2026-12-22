using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace OpsPilot.Api.Tests.Infrastructure;

public class ApiFactory : WebApplicationFactory<Program>
{
    public const string UnreachablePassword = "sentinel-db-password";

    protected virtual string ConnectionString =>
        $"Host=127.0.0.1;Port=1;Database=unreachable;Username=unreachable;Password={UnreachablePassword};Timeout=2";

    protected virtual Dictionary<string, string?> Settings() =>
        new()
        {
            ["ConnectionStrings:DefaultConnection"] = this.ConnectionString,
            ["Authentication:Development:Enabled"] = "false",
        };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ConfigureAppConfiguration(configuration =>
        {
            foreach (IConfigurationSource source in configuration.Sources
                .Where(source => source is JsonConfigurationSource { Path: "appsettings.Development.json" })
                .ToList())
            {
                configuration.Sources.Remove(source);
            }

            configuration.AddInMemoryCollection(this.Settings());
        });
    }
}
