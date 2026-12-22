using System.Data.Common;
using Microsoft.Extensions.Options;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Api.Authentication;

internal sealed class DevelopmentDataSeedingService : IHostedService
{
    private const string UndefinedTable = "42P01";
    private const string UndefinedColumn = "42703";

    private readonly DevelopmentAuthenticationOptions _options;
    private readonly DevelopmentDataSeeder _seeder;

    public DevelopmentDataSeedingService(
        IOptions<DevelopmentAuthenticationOptions> options,
        DevelopmentDataSeeder seeder
    )
    {
        this._options = options.Value;
        this._seeder = seeder;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!this._options.Enabled)
        {
            return;
        }

        Guid[] userIds = [.. this._options.Users.Select(user => user.Id)];
        SeedMembership[] memberships =
        [
            .. this._options.Users.SelectMany(user => user.Workspaces.Select(membership =>
                new SeedMembership(user.Id, membership.WorkspaceId, membership.Role!.Value))),
        ];

        try
        {
            await this._seeder.SeedAsync(userIds, memberships, cancellationToken);
        }
        catch (DbException exception) when (exception.SqlState is UndefinedTable or UndefinedColumn)
        {
            throw new InvalidOperationException(
                "The database schema is missing or out of date. Apply the migrations before starting the API; it does not migrate on its own.",
                exception
            );
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
