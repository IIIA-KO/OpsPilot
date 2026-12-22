using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OpsPilot.Api.Authentication;

namespace OpsPilot.Api.Tests.Infrastructure;

public class InvestigationApiFactory : WebApplicationFactory<Program>
{
    public static readonly Guid Alice = Guid.Parse("0193f0a0-0000-7000-8000-000000000101");
    public static readonly Guid Vic = Guid.Parse("0193f0a0-0000-7000-8000-000000000102");
    public static readonly Guid Bob = Guid.Parse("0193f0a0-0000-7000-8000-000000000103");
    public static readonly Guid WorkspaceOne = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a1");
    public static readonly Guid WorkspaceTwo = Guid.Parse("0193f0a0-0000-7000-8000-0000000001a2");

    protected virtual int InvestigationCreationPermitLimit => 1000;

    public HttpClient ClientFor(Guid userId)
    {
        HttpClient client = this.CreateClient();
        client.DefaultRequestHeaders.Add(DevelopmentAuthenticationHandler.UserHeader, userId.ToString());
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Authentication:Development:Enabled"] = "true",
                    ["Authentication:Development:Users:0:Id"] = Alice.ToString(),
                    ["Authentication:Development:Users:0:Workspaces:0:WorkspaceId"] = WorkspaceOne.ToString(),
                    ["Authentication:Development:Users:0:Workspaces:0:Role"] = "Member",
                    ["Authentication:Development:Users:1:Id"] = Vic.ToString(),
                    ["Authentication:Development:Users:1:Workspaces:0:WorkspaceId"] = WorkspaceOne.ToString(),
                    ["Authentication:Development:Users:1:Workspaces:0:Role"] = "Viewer",
                    ["Authentication:Development:Users:2:Id"] = Bob.ToString(),
                    ["Authentication:Development:Users:2:Workspaces:0:WorkspaceId"] = WorkspaceTwo.ToString(),
                    ["Authentication:Development:Users:2:Workspaces:0:Role"] = "Member",
                    ["RateLimiting:InvestigationCreation:PermitLimit"] =
                        this.InvestigationCreationPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["RateLimiting:InvestigationCreation:WindowSeconds"] = "60",
                }
            ));
    }
}

public sealed class RateLimitedInvestigationApiFactory : InvestigationApiFactory
{
    protected override int InvestigationCreationPermitLimit => 2;
}
