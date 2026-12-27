using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Jobs;

namespace OpsPilot.Infrastructure.Tests;

public sealed class JobQueueTests : DatabaseTest
{
    [Fact]
    public async Task Claim_ShouldLeaveRoomForOtherWorkspaces_WhenOneReachedItsLimit()
    {
        await this.Host.CreateAsync();
        await this.Host.CreateAsync();
        this.Host.CurrentUser.UserId = TestHost.Bob;
        await this.Host.CreateAsync(workspaceId: TestHost.WorkspaceTwo);

        ClaimedJob? first = await this.ClaimWithLimitOfOneAsync();
        ClaimedJob? second = await this.ClaimWithLimitOfOneAsync();
        ClaimedJob? third = await this.ClaimWithLimitOfOneAsync();
        this.Host.Clock.Advance(TestHost.Lease);
        ClaimedJob? afterLease = await this.ClaimWithLimitOfOneAsync();

        Assert.Equal(TestHost.WorkspaceOne, first?.WorkspaceId);
        Assert.Equal(TestHost.WorkspaceTwo, second?.WorkspaceId);
        Assert.Null(third);
        Assert.NotNull(afterLease);
    }

    [Fact]
    public async Task Claim_ShouldTakeCancelledJobAtOnce_WhenWorkspaceReachedItsLimit()
    {
        Guid waitingForRetry = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ => throw new TransientJobException("try later");
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        Guid running = (await this.Host.CreatedAsync()).Id;

        ClaimedJob? first = await this.ClaimWithLimitOfOneAsync();
        await this.Host.CancelAsync(waitingForRetry);
        ClaimedJob? second = await this.ClaimWithLimitOfOneAsync();

        Assert.Equal(running, first?.InvestigationId);
        Assert.Equal(waitingForRetry, second?.InvestigationId);
    }

    private Task<ClaimedJob?> ClaimWithLimitOfOneAsync() =>
        this.Host.QueryAsync(context => new JobQueue(context, new JobOptions { MaximumConcurrentJobsPerWorkspace = 1 })
            .ClaimAsync("worker", TestHost.Lease, this.Host.Clock.GetUtcNow(), TestContext.Current.CancellationToken));

    [Fact]
    public async Task Claim_ShouldNeverReturnSameJobTwice_WhenConnectionsAreParallel()
    {
        for (int index = 0; index < 30; index++)
        {
            await this.Host.CreatedAsync($"investigation {index}");
        }

        ClaimedJob[][] claimed = await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(
            async () =>
            {
                List<ClaimedJob> mine = [];
                while (await this.Host.ClaimAsync($"worker-{worker}") is { } job)
                {
                    mine.Add(job);
                }

                return mine.ToArray();
            },
            TestContext.Current.CancellationToken
        )));

        ClaimedJob[] all = [.. claimed.SelectMany(x => x)];
        Assert.Equal(30, all.Length);
        Assert.Equal(30, all.Select(x => x.Id).Distinct().Count());
        Assert.Equal(30, all.Select(x => x.LeaseToken).Distinct().Count());
        Assert.All(all, job => Assert.Equal(1, job.Attempts));
    }

    [Fact]
    public async Task Claim_ShouldCreateTokenThatFitsColumn_WhenWorkerNameIsLong()
    {
        await this.Host.CreatedAsync();

        ClaimedJob job = await this.Host.ClaimedAsync(new string('w', 500));

        Assert.Equal(BackgroundJob.LeaseTokenMaxLength, job.LeaseToken.Length);
    }

    [Fact]
    public async Task Claim_ShouldReclaimJobAndBlockStaleWorker_WhenLeaseIsExpired()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        ClaimedJob stale = await this.Host.ClaimedAsync("first");
        Assert.Null(await this.Host.ClaimAsync("second"));
        this.Host.Clock.Advance(TestHost.Lease);
        ClaimedJob current = await this.Host.ClaimedAsync("second");

        HeartbeatResult heartbeat = await this.HeartbeatAsync(stale);
        JobWriteResult transition = await this.Host.WriteAsync(stale, ProcessingDecisions.Begin);
        JobWriteResult completion = await this.Host.WriteAsync(stale, (_, _) => JobDisposition.Complete);
        bool released = await this.ReleaseAsync(stale);

        Assert.Equal(2, current.Attempts);
        Assert.False(heartbeat.LeaseHeld);
        Assert.False(transition.LeaseHeld);
        Assert.False(completion.LeaseHeld);
        Assert.False(released);
        Assert.Equal(InvestigationStatus.Queued, (await this.Host.InvestigationAsync(id)).Status);
        BackgroundJob job = await this.Host.JobAsync();
        Assert.Equal(BackgroundJobStatus.Processing, job.Status);
        Assert.Equal(current.LeaseToken, job.LockedBy);
    }

    [Fact]
    public async Task Heartbeat_ShouldExtendLeaseAndReportCancellationRequest()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        ClaimedJob job = await this.Host.ClaimedAsync();
        await this.Host.WriteAsync(job, ProcessingDecisions.Begin);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(100));

        HeartbeatResult before = await this.HeartbeatAsync(job);
        await this.Host.CancelAsync(id);
        HeartbeatResult after = await this.HeartbeatAsync(job);
        this.Host.Clock.Advance(TimeSpan.FromSeconds(100));

        Assert.Equal(new HeartbeatResult(true, false), before);
        Assert.Equal(new HeartbeatResult(true, true), after);
        Assert.Null(await this.Host.ClaimAsync("other"));
    }

    [Fact]
    public async Task Release_ShouldReturnJobAndRefundAttempt()
    {
        await this.Host.CreatedAsync();
        ClaimedJob job = await this.Host.ClaimedAsync();

        Assert.True(await this.ReleaseAsync(job));

        BackgroundJob released = await this.Host.JobAsync();
        Assert.Equal(BackgroundJobStatus.Pending, released.Status);
        Assert.Equal(0, released.Attempts);
        Assert.Null(released.LockedBy);
        Assert.Null(released.LockedUntil);
        Assert.Equal(1, (await this.Host.ClaimedAsync()).Attempts);
    }

    [Theory]
    [InlineData(false, InvestigationStatus.Failed, "Failed")]
    [InlineData(true, InvestigationStatus.Cancelled, "Cancelled")]
    public async Task Sweep_ShouldCloseJobs_WhenEveryAttemptIsUsed(
        bool cancel,
        InvestigationStatus expected,
        string expectedJob
    )
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        ClaimedJob job = await this.ExhaustAsync();
        await this.Host.WriteAsync(job, ProcessingDecisions.Begin);
        if (cancel)
        {
            await this.Host.CancelAsync(id);
        }

        Assert.Equal(0, await this.Host.SweepAsync());
        this.Host.Clock.Advance(TestHost.Lease);
        Assert.Null(await this.Host.ClaimAsync());
        int[] swept = await Task.WhenAll(this.Host.SweepAsync(), this.Host.SweepAsync());

        Assert.Equal(1, swept.Sum());
        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal(expected, investigation.Status);
        Assert.Equal(cancel ? null : "Investigations.ProcessingInterrupted", investigation.Failure?.Code);
        BackgroundJob closed = await this.Host.JobAsync();
        Assert.Equal(expectedJob, closed.Status.ToString());
        Assert.Equal(cancel ? null : "Jobs.LeaseExpired", closed.LastErrorCode);
        Assert.Null(closed.LockedBy);
    }

    [Fact]
    public async Task Sweep_ShouldCloseJob_WhenInvestigationIsAlreadyCancelled()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.ExhaustAsync();
        await this.Host.CancelAsync(id);
        this.Host.Clock.Advance(TestHost.Lease);

        Assert.Equal(1, await this.Host.SweepAsync());

        Assert.Equal(BackgroundJobStatus.Cancelled, (await this.Host.JobAsync()).Status);
    }

    private async Task<ClaimedJob> ExhaustAsync()
    {
        ClaimedJob job = await this.Host.ClaimedAsync();
        for (int attempt = 2; attempt <= job.MaxAttempts; attempt++)
        {
            this.Host.Clock.Advance(TestHost.Lease);
            job = await this.Host.ClaimedAsync();
        }

        return job;
    }

    private Task<HeartbeatResult> HeartbeatAsync(ClaimedJob job) =>
        this.Host.RunAsync((IJobQueue queue) => queue.HeartbeatAsync(
            job,
            TestHost.Lease,
            this.Host.Clock.GetUtcNow(),
            TestContext.Current.CancellationToken
        ));

    private Task<bool> ReleaseAsync(ClaimedJob job) =>
        this.Host.RunAsync((IJobQueue queue) =>
            queue.ReleaseAsync(job, this.Host.Clock.GetUtcNow(), TestContext.Current.CancellationToken));
}
