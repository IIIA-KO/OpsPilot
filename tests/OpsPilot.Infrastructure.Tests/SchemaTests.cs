using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Npgsql;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class SchemaTests : DatabaseTest
{
    [Fact]
    public async Task Migration_ShouldApplyToEmptyDatabaseWithoutPendingModelChanges()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using PostgresDatabase empty = await PostgresDatabase.CreateAsync(migrate: false, cancellationToken);
        await using ServiceProvider services = new ServiceCollection()
            .AddPersistence()
            .Configure<PersistenceOptions>(options => options.ConnectionString = empty.ConnectionString)
            .BuildServiceProvider();
        DatabaseMigrator migrator = services.GetRequiredService<DatabaseMigrator>();

        await migrator.MigrateAsync(cancellationToken);
        await migrator.MigrateAsync(cancellationToken);

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        OpsPilotDbContext context = scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(cancellationToken));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task RowVersion_ShouldUseSystemColumn()
    {
        await using var connection = new NpgsqlConnection(this.Host.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*) FROM information_schema.columns WHERE table_name = 'investigations' AND column_name IN ('xmin', 'version')";

        Assert.Equal(0L, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Job_ShouldBeRejected_WhenInvestigationBelongsToAnotherWorkspace()
    {
        Guid investigationId = (await this.Host.CreatedAsync()).Id;
        await this.Host.QueryAsync(context => context.Jobs.ExecuteDeleteAsync(TestContext.Current.CancellationToken));

        DbUpdateException exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => this.AddJobAsync(TestHost.WorkspaceTwo, investigationId)
        );

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task Job_ShouldBeRejected_WhenInvestigationAlreadyHasActiveJob()
    {
        Guid investigationId = (await this.Host.CreatedAsync()).Id;

        DbUpdateException exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => this.AddJobAsync(TestHost.WorkspaceOne, investigationId)
        );

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(exception.InnerException).SqlState);
    }

    [Fact]
    public async Task Job_ShouldBeRejected_WhenProcessingWithoutLease()
    {
        await this.Host.CreatedAsync();

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => this.Host.QueryAsync(context =>
            context.Database.ExecuteSqlRawAsync(
                "UPDATE background_jobs SET status = 'Processing'",
                TestContext.Current.CancellationToken
            )));

        Assert.Equal("ck_background_job_lease", exception.ConstraintName);
    }

    [Fact]
    public async Task ReadinessChecks_ShouldReportHealthy_WhenDatabaseIsMigrated()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPersistence().Configure<PersistenceOptions>(options => options.ConnectionString = this.Host.ConnectionString);
        services.AddHealthChecks().AddDatabaseCheck();
        await using ServiceProvider provider = services.BuildServiceProvider();

        HealthReport report = await provider.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.Equal(["database", "migrations"], report.Entries.Keys.Order());
        Assert.All(report.Entries.Values, entry => Assert.Contains("ready", entry.Tags));
    }

    [Fact]
    public void Persistence_ShouldFailValidation_WhenConnectionStringIsMissing()
    {
        using ServiceProvider provider = new ServiceCollection().AddPersistence().BuildServiceProvider();

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<PersistenceOptions>>().Value
        );

        Assert.Equal("ConnectionStrings:DefaultConnection is required.", exception.Message);
    }

    private Task<int> AddJobAsync(Guid workspaceId, Guid investigationId)
    {
        return this.Host.QueryAsync(context =>
        {
            context.Jobs.Add(new BackgroundJob
            {
                Id = Guid.CreateVersion7(),
                WorkspaceId = workspaceId,
                InvestigationId = investigationId,
                InitiatedByUserId = TestHost.Alice,
                MaxAttempts = 3,
                AvailableAt = TestHost.Start,
                CreatedAt = TestHost.Start,
                UpdatedAt = TestHost.Start,
            });

            return context.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
    }
}
