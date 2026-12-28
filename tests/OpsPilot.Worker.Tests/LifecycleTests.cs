using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Worker.Jobs;

namespace OpsPilot.Worker.Tests;

public sealed class LifecycleTests
{
    [Fact]
    public async Task Shutdown_ShouldFinishShortJobAndReleaseLongJobWithoutSpendingAttempt()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid shortJob = await database.CreateInvestigationAsync();
        Guid longJob = await database.CreateInvestigationAsync();
        var finishShort = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new FakeSteps
        {
            Collect = async (investigation, cancellationToken) =>
            {
                Task wait = investigation.Id == shortJob
                    ? finishShort.Task.WaitAsync(cancellationToken)
                    : Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                await wait;
                return new Success();
            },
        };
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            steps,
            new() { ["MaximumConcurrentJobs"] = "2" },
            TimeSpan.FromSeconds(3)
        );
        await Wait.UntilAsync(() => steps.Active == 2, "both jobs are running");
        Guid waiting = await database.CreateInvestigationAsync();

        Task stopping = worker.StopAsync();
        await Wait.UntilAsync(() => worker.Logs.Contains("Stopped claiming jobs"), "claiming has stopped");
        finishShort.SetResult();
        await stopping;

        Assert.Equal("Completed", (await database.JobAsync(shortJob)).Status);
        Assert.Equal("Analyzing", (await database.InvestigationAsync(shortJob)).Status);
        Assert.Equal("CollectingEvidence", (await database.InvestigationAsync(longJob)).Status);
        JobRow released = await database.JobAsync(longJob);
        Assert.Equal("Pending", released.Status);
        Assert.Equal(0, released.Attempts);
        Assert.Null(released.LockedBy);
        Assert.Equal("Queued", (await database.InvestigationAsync(waiting)).Status);
        Assert.Equal(0, (await database.JobAsync(waiting)).Attempts);
    }

    [Fact]
    public async Task Worker_ShouldKeepRunning_WhenDatabaseIsUnavailable()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        Guid running = await database.CreateInvestigationAsync();
        int calls = 0;
        var interrupted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var steps = new FakeSteps
        {
            Collect = async (_, cancellationToken) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                {
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    }
                    finally
                    {
                        interrupted.TrySetResult();
                    }
                }

                return new Success();
            },
        };
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            steps,
            new() { ["LeaseDurationSeconds"] = "10" }
        );
        await Wait.UntilAsync(() => steps.Active == 1, "the step is running");
        using HttpClient client = worker.CreateClient();
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "/health/ready"));

        await database.SetAvailableAsync(false);

        await Wait.UntilAsync(() => interrupted.Task.IsCompleted, "the job is interrupted");
        await Wait.UntilAsync(() => worker.Logs.Contains("could not record its outcome"), "the job gave up");
        await Wait.UntilAsync(() => worker.Logs.Contains("in a row"), "polling failed");
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "/health/live"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(client, "/health/ready"));

        await database.SetAvailableAsync(true);

        await database.WaitForStatusAsync(running, "Completed");
        Assert.Equal(2, (await database.JobAsync(running)).Attempts);
        Guid next = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(next, "Completed");
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "/health/ready"));
    }

    [Fact]
    public async Task JobOptions_ShouldBeBoundFromConfiguration()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            jobOptions: new() { ["MaximumConcurrentJobs"] = "7" }
        );

        Assert.Equal(7, worker.Services.GetRequiredService<JobOptions>().MaximumConcurrentJobs);
    }

    [Fact]
    public async Task ShutdownBudget_ShouldFitInsideComposeStopGracePeriod()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await TestWorker.StartAsync(database);
        var defaults = new WorkerTimings();

        Assert.True(defaults.GracePeriod + defaults.ReleaseTimeout + defaults.ClaimStopTimeout < defaults.ShutdownTimeout);
        Assert.True(defaults.ShutdownTimeout < TimeSpan.FromSeconds(30));
        HostOptions host = worker.Services.GetRequiredService<IOptions<HostOptions>>().Value;
        Assert.Equal(defaults.ShutdownTimeout, host.ShutdownTimeout);
        Assert.True(host.ServicesStopConcurrently);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using HttpResponseMessage response = await client.GetAsync(
            new Uri(path, UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        return response.StatusCode;
    }
}
