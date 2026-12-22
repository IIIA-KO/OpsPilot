using Microsoft.EntityFrameworkCore;

namespace OpsPilot.Infrastructure.Persistence;

internal static class DbContextSetup
{
    public static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
    }
}
