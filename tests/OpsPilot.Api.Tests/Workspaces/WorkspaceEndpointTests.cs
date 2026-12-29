using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;
using Serilog;

namespace OpsPilot.Api.Tests.Workspaces;

public sealed class WorkspaceEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public WorkspaceEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Invitation_ShouldLetANewPersonJoinWithoutLoggingTheCode()
    {
        var sink = new CollectingSink();
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSerilog(
                configuration => configuration.MinimumLevel.Verbose().WriteTo.Sink(sink),
                preserveStaticLogger: true
            )));
        (Guid workspace, Guid admin) = await this.WorkspaceAsync(WorkspaceRole.Admin);
        using var manager = new Browser(factory);
        await manager.SignInAsync(admin);
        string email = $"{Guid.NewGuid():N}@example.test";

        using HttpResponseMessage invited =
            await manager.PostAsync($"{Path(workspace)}/invitations", new { email, role = "member" });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        Assert.True(invited.Headers.CacheControl!.NoStore);
        string code = (await ApiJson.ReadAsync(invited)).GetProperty("code").GetString()!;
        using HttpResponseMessage open = await manager.GetAsync($"{Path(workspace)}/invitations");
        string list = await open.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(email, list);
        Assert.DoesNotContain("code", list, StringComparison.OrdinalIgnoreCase);

        using var person = new Browser(factory);
        await person.RefreshTokenAsync();
        using HttpResponseMessage without = await person.SendAsync(HttpMethod.Post, Invitations("preview"), new { code });
        using HttpResponseMessage wrong = await person.PostAsync(Invitations("preview"), new { code = "AAAAA" });
        using HttpResponseMessage preview = await person.PostAsync(Invitations("preview"), new { code });
        using HttpResponseMessage anonymous = await person.PostAsync(Invitations("accept"), new { code });
        using HttpResponseMessage registered = await person.PostAsync(
            Invitations("register"),
            new { code, displayName = "Nina", password = TestAccounts.Password }
        );

        Assert.Equal("General.InvalidAntiforgeryToken", await CodeOfAsync(without));
        Assert.Equal((HttpStatusCode.BadRequest, "Invitations.Invalid"), (wrong.StatusCode, await CodeOfAsync(wrong)));
        Assert.Equal(email, (await ApiJson.ReadAsync(preview)).GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, registered.StatusCode);
        using HttpResponseMessage login = await person.LoginAsync(email);
        JsonElement joined = (await ApiJson.ReadAsync(login)).GetProperty("workspaces")[0];
        Assert.Equal((workspace, "Member"), (joined.GetProperty("id").GetGuid(), joined.GetProperty("role").GetString()));
        Assert.NotEmpty(sink.Text);
        Assert.DoesNotContain(code, sink.Text);
        Assert.DoesNotContain(TestAccounts.Password, sink.Text);
    }

    [Theory]
    [InlineData("GET", "members")]
    [InlineData("PUT", "members/0193f0a0-0000-7000-8000-000000000999")]
    [InlineData("DELETE", "members/0193f0a0-0000-7000-8000-000000000999")]
    [InlineData("GET", "invitations")]
    [InlineData("POST", "invitations")]
    [InlineData("DELETE", "invitations/0193f0a0-0000-7000-8000-000000000999")]
    [InlineData("GET", "audit-events")]
    [InlineData("PUT", "")]
    public async Task Management_ShouldBeForManagersOfThisWorkspace(string method, string path)
    {
        (Guid workspace, Guid member) = await this.WorkspaceAsync(WorkspaceRole.Member);
        Guid outsider = (await this.WorkspaceAsync(WorkspaceRole.Owner)).User;
        object body = new { email = "a@example.test", role = "Member", name = "New" };
        string address = $"{Path(workspace)}/{path}".TrimEnd('/');
        using var asMember = new Browser(this._factory);
        await asMember.SignInAsync(member);
        using var asOutsider = new Browser(this._factory);
        await asOutsider.SignInAsync(outsider);
        var verb = new HttpMethod(method);
        object? sent = method is "GET" or "DELETE" ? null : body;

        using HttpResponseMessage denied = await asMember.SendAsync(verb, address, sent, asMember.Token);
        using HttpResponseMessage hidden = await asOutsider.SendAsync(verb, address, sent, asOutsider.Token);

        Assert.Equal((HttpStatusCode.Forbidden, "Workspaces.AccessDenied"), (denied.StatusCode, await CodeOfAsync(denied)));
        Assert.Equal((HttpStatusCode.NotFound, "Workspaces.NotFound"), (hidden.StatusCode, await CodeOfAsync(hidden)));
    }

    [Fact]
    public async Task Members_ShouldBeListedChangedAndRemoved()
    {
        (Guid workspace, Guid owner) = await this.WorkspaceAsync(WorkspaceRole.Owner);
        Guid member = await this._factory.AddUserAsync(workspace);
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(owner);
        string path = $"{Path(workspace)}/members";

        using HttpResponseMessage invalid =
            await browser.SendAsync(HttpMethod.Put, $"{path}/{member}", new { role = "1" }, browser.Token);
        using HttpResponseMessage changed =
            await browser.SendAsync(HttpMethod.Put, $"{path}/{member}", new { role = "Admin" }, browser.Token);
        using HttpResponseMessage listed = await browser.GetAsync(path);
        using HttpResponseMessage last = await browser.SendAsync(HttpMethod.Delete, $"{path}/{owner}", null, browser.Token);
        using HttpResponseMessage removed = await browser.SendAsync(HttpMethod.Delete, $"{path}/{member}", null, browser.Token);
        using HttpResponseMessage again = await browser.SendAsync(HttpMethod.Delete, $"{path}/{member}", null, browser.Token);

        Assert.Equal("Workspaces.InvalidRole", await CodeOfAsync(invalid));
        Assert.Equal("Admin", (await ApiJson.ReadAsync(changed)).GetProperty("role").GetString());
        Assert.Equal(2, (await ApiJson.ReadAsync(listed)).GetProperty("totalCount").GetInt32());
        Assert.Equal((HttpStatusCode.Conflict, "Accounts.LastOwner"), (last.StatusCode, await CodeOfAsync(last)));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal("Workspaces.MemberNotFound", await CodeOfAsync(again));
    }

    [Fact]
    public async Task AuditEvents_ShouldShowOnlyThisWorkspaceAndNameThePeople()
    {
        (Guid workspace, Guid owner) = await this.WorkspaceAsync(WorkspaceRole.Owner);
        Guid member = await this._factory.AddUserAsync(workspace);
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(owner);
        using HttpResponseMessage renamed =
            await browser.SendAsync(HttpMethod.Put, Path(workspace), new { name = " Payments " }, browser.Token);
        using HttpResponseMessage removed =
            await browser.SendAsync(HttpMethod.Delete, $"{Path(workspace)}/members/{member}", null, browser.Token);
        (Guid other, Guid otherOwner) = await this.WorkspaceAsync(WorkspaceRole.Owner);
        using var otherBrowser = new Browser(this._factory);
        await otherBrowser.SignInAsync(otherOwner);
        using HttpResponseMessage elsewhere =
            await otherBrowser.SendAsync(HttpMethod.Put, Path(other), new { name = "Elsewhere" }, otherBrowser.Token);
        string path = $"{Path(workspace)}/audit-events";

        using HttpResponseMessage all = await browser.GetAsync(path);
        using HttpResponseMessage people = await browser.GetAsync($"{path}?category=people");
        using HttpResponseMessage person = await browser.GetAsync($"{path}?personId={member}");
        using HttpResponseMessage later =
            await browser.GetAsync($"{path}?from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}");
        using HttpResponseMessage wrong = await browser.GetAsync($"{path}?category=everything");
        using HttpResponseMessage large = await browser.GetAsync($"{path}?pageSize=1000");

        Assert.Equal("Payments", (await ApiJson.ReadAsync(renamed)).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, elsewhere.StatusCode);
        Assert.Equal(["WorkspaceMembership.Removed", "Workspace.Renamed"], await ActionsAsync(all));
        Assert.Equal(["WorkspaceMembership.Removed"], await ActionsAsync(people));
        Assert.Equal(["WorkspaceMembership.Removed"], await ActionsAsync(person));
        Assert.Empty(await ActionsAsync(later));
        JsonElement first = (await ApiJson.ReadAsync(all)).GetProperty("items")[0];
        Assert.Equal("Test user", first.GetProperty("actorName").GetString());
        Assert.Equal("Test user", first.GetProperty("resourceName").GetString());
        Assert.False(first.TryGetProperty("ipAddress", out _));
        Assert.Equal("General.InvalidCategory", await CodeOfAsync(wrong));
        Assert.Equal(HttpStatusCode.BadRequest, large.StatusCode);
    }

    [Fact]
    public async Task AuditEvents_ShouldNameInvestigations()
    {
        (Guid workspace, Guid owner) = await this.WorkspaceAsync(WorkspaceRole.Owner);
        await this._factory.SeedIntegrationAsync(workspace);
        using HttpClient client = this._factory.ClientFor(owner);
        Guid investigation = await ApiJson.CreateIdAsync(client, workspace, ApiJson.CreateRequest("Slow checkout", workspaceId: workspace));

        using HttpResponseMessage events = await client.GetAsync(
            $"{Path(workspace)}/audit-events?category=investigations",
            TestContext.Current.CancellationToken
        );

        JsonElement created = (await ApiJson.ReadAsync(events)).GetProperty("items")[0];
        Assert.Equal((investigation, "Slow checkout"),
            (created.GetProperty("resourceId").GetGuid(), created.GetProperty("resourceName").GetString()));
    }

    [Fact]
    public async Task Workspace_ShouldBeReadableByItsMembers()
    {
        (Guid workspace, Guid viewer) = await this.WorkspaceAsync(WorkspaceRole.Viewer);
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(viewer);

        using HttpResponseMessage response = await browser.GetAsync(Path(workspace));

        Assert.Equal("Test workspace", (await ApiJson.ReadAsync(response)).GetProperty("name").GetString());
    }

    private static string Path(Guid workspace) => $"/api/v1/workspaces/{workspace}";

    private static string Invitations(string action) => $"/api/v1/auth/invitations/{action}";

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response) =>
        (await ApiJson.ReadAsync(response)).GetProperty("code").GetString();

    private static async Task<string?[]> ActionsAsync(HttpResponseMessage response) =>
        [.. (await ApiJson.ReadAsync(response)).GetProperty("items").EnumerateArray().Select(x => x.GetProperty("action").GetString())];

    private async Task<(Guid Workspace, Guid User)> WorkspaceAsync(WorkspaceRole role)
    {
        var workspace = Guid.CreateVersion7();

        return (workspace, await this._factory.AddUserAsync(workspace, role));
    }
}
