using Microsoft.Extensions.Hosting;

namespace OpsPilot.Infrastructure.Persistence;

public sealed class StartupMigrationService : IHostedService
{
    private readonly DatabaseMigrator _migrator;

    public StartupMigrationService(DatabaseMigrator migrator)
    {
        this._migrator = migrator;
    }

    public Task StartAsync(CancellationToken cancellationToken) => this._migrator.MigrateAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
