using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Api.Tests.Infrastructure;

public class ApiFactory : WebApplicationFactory<Program>
{
    public const string UnreachablePassword = "sentinel-db-password";

    public ApiFactory()
    {
        this.ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    public string KeysPath { get; } = Directory.CreateTempSubdirectory("opspilot-keys-").FullName;

    protected virtual bool MigratesInDevelopment => false;

    protected virtual string ConnectionString =>
        $"Host=127.0.0.1;Port=1;Database=unreachable;Username=unreachable;Password={UnreachablePassword};Timeout=2";

    protected virtual string ApplicationConnectionString => this.ConnectionString;

    protected virtual Dictionary<string, string?> Settings() =>
        new()
        {
            ["ConnectionStrings:DefaultConnection"] = this.ApplicationConnectionString,
            ["DataProtection:KeysPath"] = this.KeysPath,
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

        if (!this.MigratesInDevelopment)
        {
            builder.ConfigureServices(services =>
            {
                foreach (ServiceDescriptor migration in services
                    .Where(x => x.ImplementationType == typeof(StartupMigrationService))
                    .ToList())
                {
                    services.Remove(migration);
                }
            });
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing && Directory.Exists(this.KeysPath))
        {
            Directory.Delete(this.KeysPath, recursive: true);
        }
    }
}
