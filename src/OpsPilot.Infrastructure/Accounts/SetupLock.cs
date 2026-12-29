using Microsoft.EntityFrameworkCore;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Accounts;

internal static class SetupLock
{
    internal const long LockKey = 7_305_112_027;

    // Issuing a code, using it and creating an owner take turns, also while there is no row to lock.
    internal static Task AcquireAsync(OpsPilotDbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockKey})", cancellationToken);
}
