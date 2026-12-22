using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace OpsPilot.Infrastructure.Persistence;

public sealed class DatabaseMigrator
{
    private readonly IServiceProvider _services;

    public DatabaseMigrator(IServiceProvider services)
    {
        this._services = services;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        OpsPilotDbContext context = scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();

        await context.Database.MigrateAsync(cancellationToken);
    }
}
