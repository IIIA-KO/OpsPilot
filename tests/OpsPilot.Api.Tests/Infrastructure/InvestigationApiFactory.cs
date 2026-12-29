using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Infrastructure;

public class InvestigationApiFactory : DatabaseApiFactory
{
    public static readonly Guid Alice = Guid.Parse("0193f0a0-0000-7000-8000-000000000101");
    public static readonly Guid Vic = Guid.Parse("0193f0a0-0000-7000-8000-000000000102");
    public static readonly Guid Bob = Guid.Parse("0193f0a0-0000-7000-8000-000000000103");
    public static readonly Guid Mia = Guid.Parse("0193f0a0-0000-7000-8000-000000000104");
    public static readonly Guid WorkspaceOne = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a1");
    public static readonly Guid WorkspaceTwo = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a2");

    protected virtual int InvestigationCreationPermitLimit => 1000;

    protected virtual int InvestigationCancellationPermitLimit => 1000;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await TestAccounts.SeedAsync(
            this.ConnectionString,
            [],
            [
                new(Alice, WorkspaceOne, WorkspaceRole.Member),
                new(Vic, WorkspaceOne, WorkspaceRole.Viewer),
                new(Bob, WorkspaceTwo, WorkspaceRole.Member),
                new(Mia, WorkspaceOne, WorkspaceRole.Member),
            ],
            TestContext.Current.CancellationToken
        );
        await TestIntegrations.SeedAsync(
            this.ConnectionString,
            [WorkspaceOne, WorkspaceTwo],
            TestContext.Current.CancellationToken
        );
    }

    // A user of its own, so that a test which changes the account cannot affect another test.
    public async Task<Guid> AddUserAsync(Guid? workspaceId = null, WorkspaceRole role = WorkspaceRole.Member)
    {
        var userId = Guid.CreateVersion7();
        await TestAccounts.SeedAsync(
            this.ConnectionString,
            [userId],
            workspaceId is { } id ? [new(userId, id, role)] : [],
            TestContext.Current.CancellationToken
        );

        return userId;
    }

    public Task SeedIntegrationAsync(Guid workspaceId) =>
        TestIntegrations.SeedAsync(this.ConnectionString, [workspaceId], TestContext.Current.CancellationToken);

    public HttpClient ClientFor(Guid userId) =>
        this.CreateDefaultClient(
            this.ClientOptions.BaseAddress,
            new SignInHandler(TestAccounts.Email(userId)),
            new CookieContainerHandler()
        );

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Production");
        base.ConfigureWebHost(builder);
    }

    protected override Dictionary<string, string?> Settings()
    {
        Dictionary<string, string?> settings = base.Settings();
        settings["RateLimiting:Authentication:PermitLimit"] = "10000";
        settings["RateLimiting:InvestigationCreation:PermitLimit"] =
            this.InvestigationCreationPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        settings["RateLimiting:InvestigationCreation:WindowSeconds"] = "60";
        settings["RateLimiting:InvestigationCancellation:PermitLimit"] =
            this.InvestigationCancellationPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return settings;
    }
}

public sealed class RateLimitedInvestigationApiFactory : InvestigationApiFactory
{
    protected override int InvestigationCreationPermitLimit => 2;

    protected override int InvestigationCancellationPermitLimit => 2;
}
