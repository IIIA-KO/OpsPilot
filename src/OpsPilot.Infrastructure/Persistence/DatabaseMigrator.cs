using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace OpsPilot.Infrastructure.Persistence;

public sealed class DatabaseMigrator
{
    public const string DuplicateEmailMessage =
        "Users exist whose emails differ only by case or surrounding spaces. Give each user a distinct email, then run the migration again.";

    public const string NonAsciiEmailMessage =
        "Users exist whose email has characters outside ASCII. Change those emails to ASCII, then run the migration again.";

    // A restored backup or a new table has no permissions for the role yet, so every run grants them again.
    private const string GrantToApplication =
        """
        DO $$
        BEGIN
            IF current_user <> 'opspilot_app' AND to_regrole('opspilot_app') IS NOT NULL THEN
                GRANT USAGE ON SCHEMA public TO opspilot_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO opspilot_app;
                GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO opspilot_app;
                REVOKE INSERT, UPDATE, DELETE ON "__EFMigrationsHistory" FROM opspilot_app;
            END IF;
        END $$
        """;

    private const long LockKey = 7_305_112_026;

    private readonly IServiceProvider _services;

    public DatabaseMigrator(IServiceProvider services)
    {
        this._services = services;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope lockScope = this._services.CreateAsyncScope();
        OpsPilotDbContext lockContext = lockScope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();
        IRelationalDatabaseCreator creator = lockContext.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }

        // EF's own lock does not stop two hosts that start together from applying the same migration twice.
        await using IDbContextTransaction migrationLock =
            await lockContext.Database.BeginTransactionAsync(cancellationToken);
        await lockContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockKey})", cancellationToken);

        await using AsyncServiceScope scope = this._services.CreateAsyncScope();
        OpsPilotDbContext context = scope.ServiceProvider.GetRequiredService<OpsPilotDbContext>();

        try
        {
            // Even without pending migrations EF creates its history table, which the role of the API may not do.
            if ((await context.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
            {
                await context.Database.MigrateAsync(cancellationToken);
            }

            await context.Database.ExecuteSqlRawAsync(GrantToApplication, cancellationToken);
        }
        catch (PostgresException exception)
            when (exception.MessageText is DuplicateEmailMessage or NonAsciiEmailMessage)
        {
            throw new MigrationRefusedException(exception.MessageText, exception);
        }
    }
}
