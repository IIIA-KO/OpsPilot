using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OpsPilotDbContext>
{
    public OpsPilotDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<OpsPilotDbContext>();
        DbContextSetup.Configure(options, "Host=localhost;Database=opspilot");

        return new OpsPilotDbContext(options.Options);
    }
}
