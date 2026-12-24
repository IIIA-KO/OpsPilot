using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Worker.Jobs;

namespace OpsPilot.Worker.Tests;

public sealed class JobLoopHealthTests
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task Liveness_ShouldFail_WhenJobLoopStopsAdvancing()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            stallTimeout: StallTimeout,
            configureServices: services => services.Replace(ServiceDescriptor.Scoped<IJobQueue, StuckQueue>())
        );
        using HttpClient client = worker.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client));
        await Wait.UntilAsync(
            async () => await StatusAsync(client) == HttpStatusCode.ServiceUnavailable,
            "liveness fails"
        );
    }

    [Fact]
    public async Task Liveness_ShouldPass_WhenEverySlotHoldsALongJob()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await database.CreateInvestigationAsync();
        var steps = new FakeSteps
        {
            Collect = async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new Success();
            },
        };
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            steps,
            new() { ["MaximumConcurrentJobs"] = "1" },
            stallTimeout: StallTimeout
        );
        await Wait.UntilAsync(() => steps.Active == 1, "the only slot is taken");
        using HttpClient client = worker.CreateClient();
        long start = TimeProvider.System.GetTimestamp();

        await Wait.UntilAsync(
            async () =>
            {
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(client));

                return TimeProvider.System.GetElapsedTime(start) > StallTimeout * 2;
            },
            "twice the stall timeout has passed"
        );

        Assert.Equal(1, steps.Active);
    }

    [Fact]
    public void StallTimeout_ShouldExceedTheLongestHealthyRound()
    {
        var timings = new WorkerTimings();
        // Npgsql's default connect and command timeouts.
        var databaseTimeouts = TimeSpan.FromSeconds(15 + 30);

        Assert.True(timings.LoopStallTimeout > timings.MaximumPollingBackoff + databaseTimeouts);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/health/live", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        return response.StatusCode;
    }

    private sealed class StuckQueue : IJobQueue
    {
        public async Task<ClaimedJob?> ClaimAsync(
            string workerName,
            TimeSpan leaseDuration,
            DateTimeOffset now,
            CancellationToken cancellationToken
        )
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

            return null;
        }

        public Task<HeartbeatResult> HeartbeatAsync(
            ClaimedJob job,
            TimeSpan leaseDuration,
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<JobWriteResult> WriteAsync(
            ClaimedJob job,
            Func<Investigation, JobDisposition> decide,
            DateTimeOffset now,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public Task<bool> ReleaseAsync(ClaimedJob job, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> SweepExhaustedAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public Task<int> RemoveFinishedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
            Task.FromResult(0);
    }
}
