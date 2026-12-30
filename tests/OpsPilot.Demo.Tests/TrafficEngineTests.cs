using System.Text.Json;
using OpsPilot.DemoTelemetry;

namespace OpsPilot.Demo.Tests;

public sealed class TrafficEngineTests
{
    [Fact]
    public void Order_ShouldPassThroughTheServicesWithOneTraceId_AndConsistentTimes()
    {
        var shop = new Simulation();
        shop.RunFor(60);

        string traceId = shop.Events.OfType<RequestEnded>()
            .First(x => x.Endpoint == Catalogue.GatewayCreateOrder && x.Status == 201)
            .TraceId;

        RequestEnded[] spans = [.. shop.Events.OfType<RequestEnded>().Where(x => x.TraceId == traceId)];
        Assert.Equal(
            ["authentication-service", "inventory-service", "payment-service", "orders-service", "api-gateway"],
            spans.Select(x => x.Endpoint.Service)
        );
        RequestEnded gateway = spans[^1];
        RequestEnded orders = spans[^2];
        Assert.All(spans[..^2], child => AssertContains(orders, child));
        AssertContains(gateway, orders);
        LogLine[] lines = [.. shop.Lines.Where(x => x.TraceId == traceId && x.Route is not null)];
        Assert.Equal(spans.Select(x => x.Endpoint.Service), lines.Select(x => x.Service));
        Assert.Equal(spans.Select(x => x.Time), lines.Select(x => x.Time));
        Assert.Equal(5, lines.Select(x => x.SpanId).Distinct().Count());
        LogLine confirmation = Assert.Single(
            shop.Lines,
            x => x.TraceId == traceId && x.Service == "order-processor"
        );
        Assert.Equal("Confirmation sent", confirmation.Message);
        Assert.True(confirmation.Time > gateway.Time - gateway.Duration);
    }

    [Fact]
    public void Events_ShouldNeverLieInTheFuture_AndShouldBeInTimeOrder()
    {
        var engine = new TrafficEngine(1);
        var time = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
        DateTimeOffset last = time;
        for (int i = 0; i < 600; i++)
        {
            DateTimeOffset now = time.AddMilliseconds(i * 500);
            foreach (TrafficEvent item in engine.Advance(now, null))
            {
                Assert.InRange(item.Time, last, now);
                last = item.Time;
            }
        }
    }

    [Theory]
    [InlineData("database-timeout")]
    [InlineData("queue-backlog")]
    public void SameSeedAndOffsets_ShouldGiveTheSameOutput_WhenTheTickSizeDiffers(string incidentId)
    {
        var fine = new Simulation(step: TimeSpan.FromMilliseconds(100));
        var coarse = new Simulation(step: TimeSpan.FromSeconds(1));

        foreach (Simulation shop in (Simulation[])[fine, coarse])
        {
            shop.RunFor(30);
            shop.Start(incidentId);
            shop.RunFor(90);
        }

        Assert.Equal(fine.Events, coarse.Events);
    }

    [Fact]
    public void Traffic_ShouldNotBurst_WhenTheHostWasPaused()
    {
        var engine = new TrafficEngine(1);
        var time = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
        engine.Advance(time, null);

        IReadOnlyList<TrafficEvent> events = engine.Advance(time.AddHours(2), null);

        Assert.True(events.Count < 100, $"{events.Count} events");
    }

    [Fact]
    public void LogLine_ShouldBeStructuredJson_WithoutEmptyFields()
    {
        var shop = new Simulation();
        shop.RunFor(30);
        shop.Start("http-5xx-spike");
        shop.RunFor(30);

        LogLine failed = shop.Lines.First(x => x.ErrorCode == "ORDER_MAPPING_FAILED" && x.Level == "error");

        using var json = JsonDocument.Parse(LokiWriter.Line(failed));
        Assert.Equal(
            [
                "message", "operation", "route", "status", "durationMs", "traceId", "spanId", "errorCode", "exception",
            ],
            json.RootElement.EnumerateObject().Select(x => x.Name)
        );
    }

    [Fact]
    public void Metrics_ShouldStayBelowTheSampleLimit_AndHaveEverySeriesFromTheStart()
    {
        var shop = new Simulation();
        int atStart = Simulation.Parse(shop.Metrics.Write()).Count;

        foreach (Incident incident in shop.Controller.Incidents)
        {
            shop.Start(incident.Id);
            shop.RunFor(900);
        }

        Dictionary<string, double> samples = Simulation.Parse(shop.Metrics.Write());
        Assert.Equal(atStart, samples.Count);
        Assert.InRange(samples.Count, 100, 999);
        Assert.All(
            samples.Where(x => x.Key.StartsWith("http_requests_in_progress", StringComparison.Ordinal)),
            x => Assert.InRange(x.Value, 0, 100)
        );
    }

    private static void AssertContains(RequestEnded parent, RequestEnded child)
    {
        Assert.True(parent.Time > child.Time, "a parent ends after its child");
        Assert.True(parent.Time - parent.Duration < child.Time - child.Duration, "a parent starts before its child");
    }
}
