using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Demo;
using OpsPilot.Infrastructure.Accounts;

namespace OpsPilot.Api.Tests.Demo;

public sealed class DemoEndpointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_ShouldGiveTheSharedVisitorAMemberSession()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using var browser = new Browser(factory);

        using HttpResponseMessage setup = await browser.GetAsync("/api/v1/auth/setup");
        JsonElement status = await ApiJson.ReadAsync(setup);
        Assert.True(status.GetProperty("demo").GetBoolean());
        Assert.False(status.GetProperty("available").GetBoolean());

        await browser.RefreshTokenAsync();
        using HttpResponseMessage signedIn = await browser.PostAsync("/api/v1/auth/demo");

        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Contains(Browser.AuthCookie, browser.Cookies.Keys);
        Assert.DoesNotContain(Browser.DeviceCookie, browser.Cookies.Keys);
        Assert.Equal(0L, await factory.ScalarAsync<long>("SELECT count(*) FROM known_devices"));
        using HttpResponseMessage me = await browser.MeAsync();
        JsonElement account = await ApiJson.ReadAsync(me);
        Assert.True(account.GetProperty("demo").GetBoolean());
        Assert.Equal(DemoIdentity.VisitorEmail, account.GetProperty("email").GetString());
        JsonElement workspace = Assert.Single(account.GetProperty("workspaces").EnumerateArray());
        Assert.Equal(("Member", DemoIdentity.WorkspaceSlug), (workspace.GetProperty("role").GetString(), workspace.GetProperty("slug").GetString()));
    }

    [Fact]
    public async Task SignIn_ShouldNeedTheAntiforgeryToken()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using var browser = new Browser(factory);

        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/demo");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "General.InvalidAntiforgeryToken");
    }

    [Theory]
    [InlineData("UPDATE workspace_memberships SET role = 'Owner' WHERE user_id IN (SELECT id FROM users WHERE email = 'visitor@demo.invalid')")]
    [InlineData("UPDATE users SET is_active = false WHERE email = 'visitor@demo.invalid'")]
    [InlineData("DELETE FROM workspace_memberships WHERE user_id IN (SELECT id FROM users WHERE email = 'visitor@demo.invalid')")]
    [InlineData("""
        WITH other AS (
            INSERT INTO workspaces (id, name, slug, is_active, created_at, updated_at)
            VALUES (gen_random_uuid(), 'Other', 'other', true, now(), now()) RETURNING id)
        INSERT INTO workspace_memberships (id, workspace_id, user_id, role, created_at)
        SELECT gen_random_uuid(), other.id, users.id, 'Member', now() FROM other, users WHERE users.email = 'visitor@demo.invalid'
        """)]
    public async Task SignIn_ShouldRefuse_WhenTheVisitorIsNotAsPrepared(string change)
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        await factory.ExecuteAsync(change);
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();

        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/demo");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Demo.NotPrepared");
        Assert.DoesNotContain(Browser.AuthCookie, browser.Cookies.Keys);
    }

    [Fact]
    public async Task SignIn_ShouldRefuse_WhenNothingIsPrepared()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(prepare: false);
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();

        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/demo");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Demo.NotPrepared");
    }

    [Fact]
    public async Task SignIn_ShouldBeRateLimited()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(
            new() { ["RateLimiting:Authentication:PermitLimit"] = "2" }
        );
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();
        List<HttpStatusCode> statuses = [];
        for (int i = 0; i < 3; i++)
        {
            using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/demo");
            statuses.Add(response.StatusCode);
            await browser.RefreshTokenAsync();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    [Theory]
    [InlineData("Member")]
    [InlineData("Owner")]
    public async Task Writes_ShouldBeRefusedForEveryEndpointButTheFiveAllowedOnes(string role)
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser browser = await factory.VisitorAsync();
        await factory.ExecuteAsync("UPDATE workspace_memberships SET role = $1 WHERE role = 'Member'", role);
        (string Method, string Route, string? Name)[] writes =
        [
            .. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .OfType<RouteEndpoint>()
                .Where(x => x.RoutePattern.RawText!.StartsWith("api/v1", StringComparison.OrdinalIgnoreCase)
                    || x.RoutePattern.RawText.StartsWith("/api/v1", StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => x.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                    .Where(method => !HttpMethods.IsGet(method))
                    .Select(method => (method, x.RoutePattern.RawText!, x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName))),
        ];
        string[] allowed = ["CreateRcaDocument", "DemoSignIn", "InvestigateDemoRun", "Logout", "StartDemoIncident"];

        Assert.True(writes.Length > 20);
        Assert.Equal(
            allowed,
            factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
                .Where(x => x.Metadata.Any(item => item.GetType().Name == "AllowedInDemo"))
                .Select(x => x.Metadata.GetRequiredMetadata<IEndpointNameMetadata>().EndpointName)
                .Order(StringComparer.Ordinal)
        );
        foreach ((string method, string route, _) in writes.Where(x => !allowed.Contains(x.Name)))
        {
            string path = "/" + System.Text.RegularExpressions.Regex.Replace(
                route.TrimStart('/'),
                @"\{[^}]+\}",
                _ => factory.WorkspaceId.ToString()
            );
            using HttpResponseMessage response = await browser.SendAsync(new HttpMethod(method), path, new { }, browser.Token);

            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {route} answered {(int)response.StatusCode}");
            Assert.Equal("Demo.NotAllowed", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        }

        using HttpResponseMessage members = await browser.GetAsync($"/api/v1/workspaces/{factory.WorkspaceId}/members");
        await AssertProblemAsync(members, HttpStatusCode.Forbidden, "Demo.NotAllowed");
        using HttpResponseMessage logout = await browser.PostAsync("/api/v1/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    [Fact]
    public async Task GetDemo_ShouldReturnTheSampleSystemWithoutTheQueryRange()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        factory.Run = factory.NewRun();
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage response = await browser.GetAsync(factory.DemoPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement demo = await ApiJson.ReadAsync(response);
        Assert.Equal(
            ["mode", "incidents", "run", "nextStartAt", "services", "errorLogs", "investigationsLeftToday"],
            demo.EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal(
            ["id", "incidentId", "startedAt", "endsAt", "readyAt", "investigationId"],
            demo.GetProperty("run").EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal(JsonValueKind.Null, demo.GetProperty("run").GetProperty("investigationId").ValueKind);
        Assert.Equal(10, demo.GetProperty("investigationsLeftToday").GetInt32());
    }

    [Fact]
    public async Task DemoEndpoints_ShouldHideEveryOtherWorkspace()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        factory.Run = factory.NewRun();
        using Browser browser = await factory.VisitorAsync();
        var other = Guid.CreateVersion7();
        Guid userId = await factory.ScalarAsync<Guid>("SELECT id FROM users WHERE email = 'visitor@demo.invalid'");
        await factory.ExecuteAsync(
            "INSERT INTO workspaces (id, name, slug, is_active, created_at, updated_at) VALUES ($1, 'Other', 'other', true, now(), now())",
            other
        );
        using HttpResponseMessage notAMember = await browser.GetAsync($"/api/v1/workspaces/{other}/demo");
        await factory.ExecuteAsync(
            "INSERT INTO workspace_memberships (id, workspace_id, user_id, role, created_at) VALUES (gen_random_uuid(), $1, $2, 'Owner', now())",
            other,
            userId
        );

        using HttpResponseMessage get = await browser.GetAsync($"/api/v1/workspaces/{other}/demo");
        using HttpResponseMessage start = await browser.PostAsync($"/api/v1/workspaces/{other}/demo/incidents/database-timeout/start");
        using HttpResponseMessage investigate = await browser.PostAsync($"/api/v1/workspaces/{other}/demo/runs/{factory.Run.Id}/investigate");

        Assert.All(
            new[] { notAMember, get, start, investigate },
            response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode)
        );
        Assert.Empty(factory.Telemetry.Requests);
    }

    [Fact]
    public async Task Start_ShouldStartTheIncidentAndShowTheNewRun()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser browser = await factory.VisitorAsync();
        using HttpResponseMessage before = await browser.GetAsync(factory.DemoPath);

        using HttpResponseMessage started = await browser.PostAsync($"{factory.DemoPath}/incidents/database-timeout/start");
        using HttpResponseMessage after = await browser.GetAsync(factory.DemoPath);

        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        Guid runId = (await ApiJson.ReadAsync(started)).GetProperty("run").GetProperty("id").GetGuid();
        Assert.Equal(runId, (await ApiJson.ReadAsync(after)).GetProperty("run").GetProperty("id").GetGuid());
        Assert.Contains(factory.Telemetry.Requests, x => x.StartsWith("POST /incidents/database-timeout/start ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Database-Timeout")]
    [InlineData("database-timeout%0A")]
    [InlineData("..%2Fstop")]
    public async Task Start_ShouldNotAskTheSampleSystem_WhenTheIncidentIdIsMalformed(string incidentId)
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage response = await browser.PostAsync($"{factory.DemoPath}/incidents/{incidentId}/start");

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Demo.IncidentNotFound");
        Assert.Empty(factory.Telemetry.Requests);
    }

    [Theory]
    [InlineData(404, HttpStatusCode.NotFound, "Demo.IncidentNotFound")]
    [InlineData(409, HttpStatusCode.Conflict, "Demo.IncidentRunning")]
    [InlineData(302, HttpStatusCode.ServiceUnavailable, "Demo.Unavailable")]
    [InlineData(500, HttpStatusCode.ServiceUnavailable, "Demo.Unavailable")]
    public async Task Start_ShouldTranslateTheAnswerOfTheSampleSystem(int answer, HttpStatusCode status, string code)
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        factory.StartStatus = answer;
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage response = await browser.PostAsync($"{factory.DemoPath}/incidents/database-timeout/start");

        await AssertProblemAsync(response, status, code);
        string body = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain(factory.Telemetry.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/", body);
    }

    [Fact]
    public async Task Changes_ShouldNeedTheAntiforgeryToken()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        factory.Run = factory.NewRun();
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage start = await browser.SendAsync(HttpMethod.Post, $"{factory.DemoPath}/incidents/database-timeout/start");
        using HttpResponseMessage investigate = await browser.SendAsync(HttpMethod.Post, $"{factory.DemoPath}/runs/{factory.Run.Id}/investigate");

        await AssertProblemAsync(start, HttpStatusCode.BadRequest, "General.InvalidAntiforgeryToken");
        await AssertProblemAsync(investigate, HttpStatusCode.BadRequest, "General.InvalidAntiforgeryToken");
        Assert.Empty(factory.Telemetry.Requests);
    }

    [Fact]
    public async Task Investigate_ShouldGiveEveryVisitorTheSameInvestigationWithoutTheCause()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(
            new() { ["Demo:MaximumInvestigationsPerDay"] = "1" }
        );
        factory.Run = factory.NewRun();
        using Browser first = await factory.VisitorAsync();
        using Browser second = await factory.VisitorAsync();
        string path = $"{factory.DemoPath}/runs/{factory.Run.Id}/investigate";

        HttpResponseMessage[] responses = await Task.WhenAll(
            first.PostAsync(path),
            first.PostAsync(path),
            second.PostAsync(path),
            second.PostAsync(path),
            first.PostAsync(path)
        );

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Accepted, response.StatusCode));
        Guid[] ids = [.. await Task.WhenAll(responses.Select(async x => (await ApiJson.ReadAsync(x)).GetProperty("id").GetGuid()))];
        Guid id = Assert.Single(ids.Distinct());
        Assert.Equal(1L, await factory.ScalarAsync<long>("SELECT count(*) FROM investigations"));
        Assert.Equal(2L, await factory.ScalarAsync<long>("SELECT count(*) FROM investigation_integrations"));
        string sent = await factory.ScalarAsync<string>(
            "SELECT concat_ws('|', title, description, service_name, impact) FROM investigations"
        );
        Assert.Contains(DemoApiFactory.Symptoms, sent);
        Assert.DoesNotContain("inventory", sent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("database", sent, StringComparison.OrdinalIgnoreCase);

        using HttpResponseMessage demo = await second.GetAsync(factory.DemoPath);
        JsonElement view = await ApiJson.ReadAsync(demo);
        Assert.Equal(id, view.GetProperty("run").GetProperty("investigationId").GetGuid());
        Assert.Equal(0, view.GetProperty("investigationsLeftToday").GetInt32());

        factory.Run = factory.NewRun();
        factory.Later();
        using HttpResponseMessage next = await first.PostAsync($"{factory.DemoPath}/runs/{factory.Run.Id}/investigate");

        await AssertProblemAsync(next, HttpStatusCode.TooManyRequests, "Demo.DailyLimitReached");
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Investigate_ShouldCountTheInvestigationsOfTheLastDayOnly_EvenWhenTheyAreDeleted()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(
            new() { ["Demo:MaximumInvestigationsPerDay"] = "1" }
        );
        await factory.ExecuteAsync(
            """
            INSERT INTO audit_events (id, workspace_id, actor_type, action, outcome, created_at)
            VALUES (gen_random_uuid(), $1, 'User', 'Investigation.Created', 'Success', now() - interval '25 hours')
            """,
            factory.WorkspaceId
        );
        factory.Run = factory.NewRun();
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage allowed = await browser.PostAsync($"{factory.DemoPath}/runs/{factory.Run.Id}/investigate");
        factory.Run = factory.NewRun();
        factory.Later();
        using HttpResponseMessage refused = await browser.PostAsync($"{factory.DemoPath}/runs/{factory.Run.Id}/investigate");

        Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
    }

    [Fact]
    public async Task Investigate_ShouldWaitUntilTheRunIsReady_AndKnowOnlyTheCurrentRun()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        factory.Run = factory.NewRun(readyIn: TimeSpan.FromMinutes(1));
        using Browser browser = await factory.VisitorAsync();
        string path = $"{factory.DemoPath}/runs/{factory.Run.Id}/investigate";

        using HttpResponseMessage early = await browser.PostAsync(path);
        using HttpResponseMessage unknown = await browser.PostAsync($"{factory.DemoPath}/runs/{Guid.NewGuid()}/investigate");
        factory.Later(TimeSpan.FromMinutes(1));
        using HttpResponseMessage ready = await browser.PostAsync(path);

        await AssertProblemAsync(early, HttpStatusCode.Conflict, "Demo.NotReady");
        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "Demo.RunNotFound");
        Assert.Equal(HttpStatusCode.Accepted, ready.StatusCode);
    }

    [Fact]
    public async Task Run_ShouldBeGone_WhenItIsAsOldAsItsInvestigationMayGet()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        RunTimes run = factory.NewRun();
        factory.Run = run;
        factory.Later(run.StartedAt.AddHours(24) - factory.Time.GetUtcNow() - TimeSpan.FromSeconds(3));
        using Browser browser = await factory.VisitorAsync();

        using HttpResponseMessage before = await browser.GetAsync(factory.DemoPath);
        factory.Later();
        using HttpResponseMessage after = await browser.GetAsync(factory.DemoPath);
        using HttpResponseMessage investigated =
            await browser.PostAsync($"{factory.DemoPath}/runs/{run.Id}/investigate");

        Assert.Equal(JsonValueKind.Object, (await ApiJson.ReadAsync(before)).GetProperty("run").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ApiJson.ReadAsync(after)).GetProperty("run").ValueKind);
        await AssertProblemAsync(investigated, HttpStatusCode.NotFound, "Demo.RunNotFound");
    }

    [Theory]
    [InlineData("true", HttpStatusCode.OK)]
    [InlineData("false", HttpStatusCode.Unauthorized)]
    public async Task Session_ShouldSurviveARestart_OnlyInDemoMode(string enabled, HttpStatusCode expected)
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser visitor = await factory.VisitorAsync();
        await using WebApplicationFactory<Program> restarted = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:Enabled"] = enabled })));
        using var returning = new Browser(restarted);
        foreach ((string name, string value) in visitor.Cookies)
        {
            returning.Cookies[name] = value;
        }

        using HttpResponseMessage me = await returning.MeAsync();

        Assert.Equal(expected, me.StatusCode);
    }

    [Fact]
    public async Task Requests_ShouldBeLimitedPerAddress_AlsoWhenTheyOnlyRead()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(
            new() { ["RateLimiting:DemoRequests:PermitLimit"] = "2" }
        );
        using var browser = new Browser(factory);
        string path = $"/api/v1/workspaces/{factory.WorkspaceId}/investigations";
        browser.Headers[PeerAddressFilter.Header] = "198.51.100.1";
        using HttpResponseMessage first = await browser.GetAsync(path);
        using HttpResponseMessage second = await browser.GetAsync(path);
        using HttpResponseMessage limited = await browser.GetAsync(path);
        using HttpResponseMessage health = await browser.GetAsync("/health/live");
        browser.Headers[PeerAddressFilter.Header] = "198.51.100.2";
        using HttpResponseMessage otherAddress = await browser.GetAsync(path);

        Assert.Equal(
            [HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.OK, HttpStatusCode.Unauthorized],
            [first.StatusCode, second.StatusCode, limited.StatusCode, health.StatusCode, otherAddress.StatusCode]
        );
    }

    [Fact]
    public async Task DemoEndpoints_ShouldBeLimitedPerAddress()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(new()
        {
            ["RateLimiting:Demo:PermitLimit"] = "1",
            ["RateLimiting:DemoState:PermitLimit"] = "1",
        });
        using Browser first = await factory.VisitorAsync();
        using Browser second = await factory.VisitorAsync();
        string start = $"{factory.DemoPath}/incidents/database-timeout/start";

        using HttpResponseMessage read = await first.GetAsync(factory.DemoPath);
        using HttpResponseMessage readAgain = await second.GetAsync(factory.DemoPath);
        using HttpResponseMessage act = await first.PostAsync(start);
        using HttpResponseMessage actAgain = await second.PostAsync(start);

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.OK, HttpStatusCode.TooManyRequests],
            [read.StatusCode, readAgain.StatusCode, act.StatusCode, actAgain.StatusCode]
        );
    }

    [Fact]
    public async Task RcaDocument_ShouldBeCreatedOnceByTheVisitor_AndNeverWrittenAgain()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser browser = await factory.VisitorAsync();
        string path = await InvestigatedAsync(factory, browser);

        using HttpResponseMessage chosenVersion = await browser.PostAsync(path, new { resultVersion = 1 });
        using HttpResponseMessage created = await browser.PostAsync(path, new { });
        using HttpResponseMessage second = await browser.PostAsync(path, new { });
        using HttpResponseMessage replaced = await browser.PostAsync(path, new { replacedRevision = 1 });
        using HttpResponseMessage read = await browser.GetAsync(path);

        await AssertProblemAsync(chosenVersion, HttpStatusCode.Forbidden, "Demo.NotAllowed");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        await AssertProblemAsync(second, HttpStatusCode.Conflict, "RcaDocuments.AlreadyExists");
        await AssertProblemAsync(replaced, HttpStatusCode.Forbidden, "Demo.NotAllowed");
        JsonElement document = await ApiJson.ReadAsync(read);
        Assert.Equal((1, DemoIdentity.VisitorName), (
            document.GetProperty("revision").GetInt32(),
            document.GetProperty("updatedBy").GetString()
        ));
        Assert.DoesNotContain("@", document.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RcaDocument_ShouldLimitEachClientAddressOnItsOwn()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync(
            new() { ["RateLimiting:RcaDocument:PermitLimit"] = "1" }
        );
        using Browser browser = await factory.VisitorAsync();
        string path = await InvestigatedAsync(factory, browser);
        browser.Headers[PeerAddressFilter.Header] = "198.51.100.1";
        using HttpResponseMessage created = await browser.PostAsync(path, new { });
        using HttpResponseMessage limited = await browser.PostAsync(path, new { });
        browser.Headers[PeerAddressFilter.Header] = "198.51.100.2";
        using HttpResponseMessage otherAddress = await browser.PostAsync(path, new { });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, otherAddress.StatusCode);
    }

    [Fact]
    public async Task Investigate_ShouldAnswerWithoutTheLock_WhenTheRunIsInvestigatedAlready()
    {
        await using DemoApiFactory factory = await DemoApiFactory.CreateAsync();
        using Browser browser = await factory.VisitorAsync();
        await InvestigatedAsync(factory, browser);
        await using NpgsqlConnection connection = await factory.OpenConnectionAsync();
        await using var command = new NpgsqlCommand($"SELECT pg_advisory_lock({SetupLock.LockKey})", connection);
        await command.ExecuteNonQueryAsync(Token);

        using HttpResponseMessage again = await browser
            .PostAsync($"{factory.DemoPath}/runs/{factory.Run!.Id}/investigate")
            .WaitAsync(TimeSpan.FromSeconds(15), Token);

        Assert.True(again.IsSuccessStatusCode, $"{again.StatusCode}");
    }

    private static async Task<string> InvestigatedAsync(DemoApiFactory factory, Browser browser)
    {
        factory.Run = factory.NewRun();
        using HttpResponseMessage response = await browser.PostAsync($"{factory.DemoPath}/runs/{factory.Run.Id}/investigate");
        Guid id = (await ApiJson.ReadAsync(response)).GetProperty("id").GetGuid();
        await factory.AnalyzeAsync(
            factory.WorkspaceId,
            id,
            await factory.ScalarAsync<Guid>("SELECT id FROM integrations WHERE provider_type = 'Loki'")
        );

        return $"/api/v1/workspaces/{factory.WorkspaceId}/investigations/{id}/rca-document";
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }
}
