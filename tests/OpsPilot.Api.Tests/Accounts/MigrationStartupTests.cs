using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class MigrationStartupTests : IClassFixture<MigrationStartupTests.MigratingApiFactory>
{
    private readonly MigratingApiFactory _factory;

    public MigrationStartupTests(MigratingApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    public async Task Startup_ShouldMigrateOnlyInDevelopmentAndOtherwiseNotBeReady(string environment, bool migrated)
    {
        await using PostgresDatabase database = await PostgresDatabase.CreateAsync(
            migrate: false,
            TestContext.Current.CancellationToken
        );
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = database.ConnectionString }));
        });
        using var browser = new Browser(factory);

        using HttpResponseMessage response = await browser.GetAsync("/health/ready");

        Assert.Equal(migrated ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = "SELECT to_regclass('public.user_sessions') IS NOT NULL";
        Assert.Equal(migrated, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    public sealed class MigratingApiFactory : ApiFactory
    {
        protected override bool MigratesInDevelopment => true;
    }
}
