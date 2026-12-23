using System.Data.Common;
using Microsoft.Extensions.Options;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Worker;

internal static partial class MigrateCommand
{
    public const string Name = "migrate";

    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(MigrateCommand));

        try
        {
            await services.GetRequiredService<DatabaseMigrator>().MigrateAsync(cancellationToken);
            LogApplied(logger);

            return 0;
        }
        catch (MigrationRefusedException exception)
        {
            LogExplanation(logger, exception.Message);
        }
        catch (OptionsValidationException exception)
        {
            LogExplanation(logger, $"Database migration failed. {string.Join(' ', exception.Failures)}");
        }
        catch (Exception exception)
        {
            // No message or stack trace: a malformed connection string can put parts of itself there.
            string sqlState = exception is DbException { SqlState: { } state } ? $" (SQLSTATE {state})" : string.Empty;
            LogFailed(logger, exception.GetType().Name, sqlState);
        }

        return 1;
    }

    [LoggerMessage(LogLevel.Critical, "{Explanation}")]
    private static partial void LogExplanation(ILogger logger, string explanation);

    [LoggerMessage(LogLevel.Information, "Database migrations are applied.")]
    private static partial void LogApplied(ILogger logger);

    [LoggerMessage(
        LogLevel.Critical,
        "Database migration failed with {ExceptionType}{SqlState}. Check ConnectionStrings:DefaultConnection and that PostgreSQL is reachable."
    )]
    private static partial void LogFailed(ILogger logger, string exceptionType, string sqlState);
}
