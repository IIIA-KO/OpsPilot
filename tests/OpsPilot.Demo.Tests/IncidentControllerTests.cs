using OpsPilot.DemoTelemetry;

namespace OpsPilot.Demo.Tests;

public sealed class IncidentControllerTests
{
    [Fact]
    public void Start_ShouldFixTheInvestigatedRange_WhenNothingRuns()
    {
        var shop = new Simulation();

        IncidentRun run = shop.Start("latency-spike");

        Assert.Equal(shop.Now, run.StartedAt);
        Assert.Equal(shop.Now.AddSeconds(300), run.EndsAt);
        Assert.Equal(shop.Now.AddSeconds(-180), run.From);
        Assert.Equal(shop.Now.AddSeconds(180), run.To);
        Assert.Equal(shop.Now.AddSeconds(190), run.ReadyAt);
    }

    [Fact]
    public void Start_ShouldBeRefused_WhileAnIncidentRunsAndDuringTheQuietTime()
    {
        var shop = new Simulation();
        IncidentRun run = shop.Start("latency-spike");

        Assert.Equal(StartResult.Busy, shop.Controller.Start("queue-backlog"));
        Assert.Equal(run.EndsAt.AddSeconds(480), shop.Controller.Current().NextStartAt);

        shop.Time.Advance(TimeSpan.FromSeconds(300 + 479));
        Assert.Equal(StartResult.Busy, shop.Controller.Start("queue-backlog"));

        shop.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(shop.Controller.Current().NextStartAt);
        Assert.Equal(run, shop.Controller.Current().Run);
        Assert.Equal(StartResult.Started, shop.Controller.Start("queue-backlog"));
    }

    [Fact]
    public void Stop_ShouldEndTheRunNowAndKeepItsRange_WhenAnIncidentRuns()
    {
        var shop = new Simulation();
        IncidentRun run = shop.Start("dependency-failure");
        shop.RunFor(20);

        shop.Controller.Stop();
        DateTimeOffset stopped = shop.Now;
        shop.RunFor(30);

        Assert.Equal(run with { EndsAt = stopped }, shop.Controller.Current().Run);
        Assert.Equal(stopped.AddSeconds(480), shop.Controller.Current().NextStartAt);
        Assert.DoesNotContain(
            shop.Events.OfType<RequestEnded>(),
            x => x.Status >= 500 && x.Time > stopped.AddSeconds(1)
        );
    }

    [Fact]
    public void Start_ShouldReportAnUnknownIncident_EvenWhileOneRuns()
    {
        var shop = new Simulation();
        shop.Start("latency-spike");

        Assert.Equal(StartResult.UnknownIncident, shop.Controller.Start("disk-full"));
    }

    [Theory]
    [InlineData(300, 180, 180, 480, true)]
    [InlineData(20, 10, 10, 0, true)]
    [InlineData(100, 101, 180, 480, false)]
    [InlineData(901, 180, 180, 480, false)]
    [InlineData(900, 241, 180, 480, false)]
    [InlineData(300, 180, 0, 480, false)]
    [InlineData(300, 180, 180, 3601, false)]
    public void Options_ShouldBeBounded(int duration, int ready, int lead, int quiet, bool valid)
    {
        var options = new IncidentOptions
        {
            DurationSeconds = duration,
            ReadySeconds = ready,
            LeadSeconds = lead,
            QuietSeconds = quiet,
        };

        Assert.Equal(valid, options.IsValid());
    }

    [Theory]
    [InlineData("latency-spike", "card provider payment external")]
    [InlineData("http-5xx-spike", "exception currency null database orders-service")]
    [InlineData("database-timeout", "database connection pool inventory")]
    [InlineData("dependency-failure", "authentication session refused connection")]
    [InlineData("queue-backlog", "queue backlog mail provider processor worker pending")]
    [InlineData("resource-saturation", "cpu memory resource thread inventory saturation")]
    public void Symptoms_ShouldNotNameTheCause(string incidentId, string causeWords)
    {
        ArgumentNullException.ThrowIfNull(causeWords);

        Incident incident = Catalogue.Incidents(300).Single(x => x.Id == incidentId);

        Assert.All(
            causeWords.Split(' '),
            word => Assert.DoesNotContain(word, incident.Symptoms, StringComparison.OrdinalIgnoreCase)
        );
    }
}
