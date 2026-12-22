using Microsoft.AspNetCore.Hosting;
using OpsPilot.Api.Authentication;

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
        base.ConfigureWebHost(builder);
    }

    protected override Dictionary<string, string?> Settings()
    {
        Dictionary<string, string?> settings = base.Settings();
        settings["Authentication:Development:Enabled"] = "true";
        AddUser(settings, 0, Alice, WorkspaceOne, "Member");
        AddUser(settings, 1, Vic, WorkspaceOne, "Viewer");
        AddUser(settings, 2, Bob, WorkspaceTwo, "Member");
        AddUser(settings, 3, Mia, WorkspaceOne, "Member");
        settings["RateLimiting:InvestigationCreation:PermitLimit"] =
            this.InvestigationCreationPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        settings["RateLimiting:InvestigationCreation:WindowSeconds"] = "60";

        return settings;
    }

    private static void AddUser(Dictionary<string, string?> settings, int index, Guid userId, Guid workspaceId, string role)
    {
        string user = $"Authentication:Development:Users:{index}";
        settings[$"{user}:Id"] = userId.ToString();
        settings[$"{user}:Workspaces:0:WorkspaceId"] = workspaceId.ToString();
        settings[$"{user}:Workspaces:0:Role"] = role;
    }
}

public sealed class RateLimitedInvestigationApiFactory : InvestigationApiFactory
{
    protected override int InvestigationCreationPermitLimit => 2;
}
