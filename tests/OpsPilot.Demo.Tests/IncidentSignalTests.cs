using OpsPilot.DemoTelemetry;

namespace OpsPilot.Demo.Tests;

public sealed class IncidentSignalTests
{
    private const string Disconnect = "CLIENT_DISCONNECTED";

    public static TheoryData<string, string[], string[], string[]> Incidents => new()
    {
        {
            "latency-spike",
            ["api-gateway", "orders-service", "payment-service"],
            [],
            ["CARD_PROVIDER_SLOW", "CARD_PROVIDER_TIMEOUT"]
        },
        { "http-5xx-spike", [], ["orders-service", "api-gateway"], ["ORDER_MAPPING_FAILED"] },
        {
            "database-timeout",
            ["inventory-service", "api-gateway", "orders-service"],
            ["inventory-service", "orders-service", "api-gateway"],
            ["DB_POOL_TIMEOUT"]
        },
        { "dependency-failure", [], ["orders-service", "api-gateway"], ["AUTH_CONNECTION_REFUSED"] },
        { "queue-backlog", ["order-processor", "api-gateway"], [], ["MAIL_PROVIDER_SLOW", "QUEUE_BACKLOG"] },
        {
            "resource-saturation",
            ["inventory-service", "api-gateway", "orders-service"],
            ["inventory-service", "orders-service", "api-gateway"],
            ["RESOURCE_PRESSURE", "WORKER_WAIT_TIMEOUT"]
        },
    };

    [Theory]
    [MemberData(nameof(Incidents))]
    public void Incident_ShouldShowInMetricsAndRecover_WhenItRunsAtTheDefaultTimings(
        string incidentId,
        string[] slow,
        string[] failing,
        string[] causes
    )
    {
        ArgumentNullException.ThrowIfNull(slow);
        ArgumentNullException.ThrowIfNull(failing);
        ArgumentNullException.ThrowIfNull(causes);
        var shop = new Simulation();
        shop.RunFor(330);

        IncidentRun run = shop.Start(incidentId);
        shop.RunUntil(run.EndsAt.AddSeconds(310));

        foreach (string service in Catalogue.Services)
        {
            Assert.True(shop.ServerErrorRate(service, run.StartedAt) < 0.01, $"{service} failed before the incident");
            Assert.True(shop.Percentile95(service, run.StartedAt) < 0.5, $"{service} was slow before the incident");
            Assert.True(shop.ServerErrorRate(service, run.EndsAt.AddSeconds(310)) < 0.01, $"{service} still fails");
            Assert.True(shop.Percentile95(service, run.EndsAt.AddSeconds(310)) < 0.5, $"{service} is still slow");
        }

        Assert.All(slow, x => Assert.True(shop.Percentile95(x, run.To) > 0.9, $"{x}: {shop.Percentile95(x, run.To)} s"));
        Assert.All(
            failing,
            x => Assert.True(shop.ServerErrorRate(x, run.To) > 0.05, $"{x}: {shop.ServerErrorRate(x, run.To)}/s")
        );

        LogLine[] investigated = [.. shop.Lines.Where(x => x.Level == "error" && x.Time >= run.From && x.Time <= run.To)];
        Assert.InRange(investigated.Length, 5, 89);
        LogLine[] ofTheIncident = [.. investigated.Where(x => x.ErrorCode != Disconnect)];
        Assert.All(ofTheIncident, x => Assert.Contains(x.ErrorCode, causes));
        Assert.True(ofTheIncident[0].Time - run.StartedAt < TimeSpan.FromSeconds(60), "the cause shows too late");
        Assert.All(investigated.Where(x => x.Time < run.StartedAt), x => Assert.Equal(Disconnect, x.ErrorCode));
        Assert.DoesNotContain(
            shop.Lines,
            x => x.Level == "error" && x.ErrorCode != Disconnect && x.Time > run.EndsAt.AddSeconds(15)
        );
    }

    [Fact]
    public void Baseline_ShouldStaySteadyWithRareNeutralErrors_WhenNoIncidentRuns()
    {
        var shop = new Simulation();

        shop.RunFor(600);

        Assert.InRange(shop.Events.OfType<RequestEnded>().Count(x => x.Endpoint.Service == "api-gateway"), 2350, 2450);
        LogLine[] errors = [.. shop.Lines.Where(x => x.Level == "error")];
        Assert.InRange(errors.Length, 5, 15);
        Assert.All(errors, x => Assert.Equal(Disconnect, x.ErrorCode));
        Assert.DoesNotContain(shop.Events.OfType<RequestEnded>(), x => x.Status >= 500);
        Assert.All(Catalogue.Services, x => Assert.True(shop.Percentile95(x, shop.Now) < 0.5, x));
    }

    [Fact]
    public void QueueBacklog_ShouldGrowAndDrain_WhenTheMailProviderIsSlow()
    {
        var shop = new Simulation();
        shop.RunFor(30);
        IncidentRun run = shop.Start("queue-backlog");

        shop.RunUntil(run.To);
        int atReady = shop.Events.OfType<PendingJobs>().Last().Count;
        shop.RunUntil(run.EndsAt.AddSeconds(90));

        Assert.True(atReady > 100, $"{atReady} jobs pending");
        Assert.InRange(shop.Events.OfType<PendingJobs>().Last().Count, 0, 5);
    }

    [Fact]
    public void DependencyFailure_ShouldRecordNoRequests_ForTheUnreachableService()
    {
        var shop = new Simulation();
        shop.RunFor(30);
        IncidentRun run = shop.Start("dependency-failure");

        shop.RunFor(120);

        Assert.DoesNotContain(
            shop.Events.OfType<RequestEnded>(),
            x => x.Endpoint.Service == "authentication-service" && x.Time > run.StartedAt.AddSeconds(1)
        );
        (ServiceActivity[] services, ErrorLogEntry[] errorLogs) = shop.Activity.Read(shop.Now);
        ResourcesSampled resources = shop.Events.OfType<ResourcesSampled>()
            .Last(x => x.Service == "authentication-service");
        Assert.Equal((0, 0), (resources.CpuSeconds, resources.MemoryBytes));
        ServiceActivity authentication = services.Single(x => x.Name == "authentication-service");
        Assert.Equal(new ServiceActivity("authentication-service", 0, 0, 0), authentication);
        Assert.Equal(Catalogue.Services, services.Select(x => x.Name));
        Assert.Equal(8, errorLogs.Length);
        Assert.Equal(errorLogs.OrderByDescending(x => x.Time), errorLogs);
    }
}
