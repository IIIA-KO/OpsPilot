using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure.Jobs;
using OpsPilot.Testing;

namespace OpsPilot.Infrastructure.Tests;

public sealed class ProcessingTests : DatabaseTest
{
    [Fact]
    public async Task Process_ShouldCompleteInvestigation()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;

        ProcessingResult result = await this.Host.RunInvestigationAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal(InvestigationStatus.Completed, investigation.Status);
        Assert.Equal(TestHost.Start, investigation.StartedAt);
        Assert.Equal(TestHost.Start, investigation.CompletedAt);
        BackgroundJob[] jobs = await this.Host.JobsAsync();
        Assert.Equal(
            [JobType.RunInvestigation, JobType.AnalyzeInvestigation],
            jobs.OrderBy(x => x.JobType).Select(x => x.JobType)
        );
        Assert.All(jobs, x => Assert.Equal((BackgroundJobStatus.Completed, null, null), (x.Status, x.LockedBy, x.LockedUntil)));
        Assert.All(jobs, x => Assert.Equal(TestHost.Alice, x.InitiatedByUserId));
        Assert.Null(await this.Host.ClaimAsync());
    }

    [Theory]
    [InlineData(InvestigationStatus.Queued)]
    [InlineData(InvestigationStatus.CollectingEvidence)]
    [InlineData(InvestigationStatus.Analyzing)]
    public async Task Process_ShouldRecoverToCompleted_WhenWorkerCrashesInAnyRunningState(InvestigationStatus crashedIn)
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        if (crashedIn == InvestigationStatus.Analyzing)
        {
            await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        }

        ClaimedJob crashed = await this.Host.ClaimedAsync("crashed");
        if (crashedIn != InvestigationStatus.Queued)
        {
            await this.Host.WriteAsync(crashed, ProcessingDecisions.Begin);
        }

        Assert.Equal(crashedIn, (await this.Host.InvestigationAsync(id)).Status);
        this.Host.Clock.Advance(TestHost.Lease);

        ProcessingResult result = crashedIn == InvestigationStatus.Analyzing
            ? await this.Host.RunJobAsync(await this.Host.ClaimedAsync("recovery"))
            : await this.Host.RunInvestigationAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(InvestigationStatus.Completed, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(1, this.Host.Steps.Collections);
    }

    [Fact]
    public async Task Process_ShouldBackOffAndFailAfterLastAttempt_WhenFailureIsTransient()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ => throw new TransientJobException("password=hunter2 unreachable");

        ProcessingResult first = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.RetryScheduled, first.Outcome);
        BackgroundJob job = await this.Host.JobAsync();
        Assert.Equal(BackgroundJobStatus.Pending, job.Status);
        Assert.Equal(TestHost.Start.AddSeconds(5), job.AvailableAt);
        Assert.Equal("Jobs.TransientFailure", job.LastErrorCode);
        Assert.Equal("TransientJobException: password=[REDACTED] unreachable", job.LastErrorMessage);
        Assert.Equal(InvestigationStatus.CollectingEvidence, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Null(await this.Host.ClaimAsync());

        this.Host.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(ProcessingOutcome.RetryScheduled, (await this.Host.RunJobAsync(await this.Host.ClaimedAsync())).Outcome);
        Assert.Equal(this.Host.Clock.GetUtcNow().AddSeconds(10), (await this.Host.JobAsync()).AvailableAt);

        this.Host.Clock.Advance(TimeSpan.FromSeconds(10));
        ProcessingResult last = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.Failed, last.Outcome);
        Investigation investigation = await this.Host.InvestigationAsync(id);
        Assert.Equal(InvestigationStatus.Failed, investigation.Status);
        Assert.Equal(InvestigationFailure.From(InvestigationErrors.ProcessingFailed), investigation.Failure);
        Assert.Equal(BackgroundJobStatus.Failed, (await this.Host.JobAsync()).Status);
        this.Host.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Null(await this.Host.ClaimAsync());
    }

    [Fact]
    public async Task Process_ShouldFailAtOnceWithoutExposingException_WhenFailureIsPermanent()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Analyze = (_, _) => throw new InvalidOperationException("internal detail");

        ProcessingResult result = await this.Host.RunInvestigationAsync();

        Assert.Equal(ProcessingOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Exception);
        Assert.Equal(
            InvestigationFailure.From(InvestigationErrors.ProcessingFailed),
            (await this.Host.InvestigationAsync(id)).Failure
        );
        Assert.Equal("InvalidOperationException: internal detail", (await this.Host.JobAsync(JobType.AnalyzeInvestigation)).LastErrorMessage);
    }

    [Fact]
    public async Task Process_ShouldGiveJobsOfTheOldVersionAnAnalysis_WhenTheyStoppedInAnalyzing()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.QueryAsync(context => context.Database.ExecuteSqlRawAsync(
            "UPDATE investigations SET status = 'Analyzing', started_at = created_at",
            TestContext.Current.CancellationToken
        ));

        ProcessingResult result = await this.Host.RunInvestigationAsync();

        Assert.Equal(ProcessingOutcome.Completed, result.Outcome);
        Assert.Equal(InvestigationStatus.Completed, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(0, this.Host.Steps.Collections);
    }

    [Fact]
    public async Task Process_ShouldUseTheTimeLimitAndAttemptsOfTheAnalysis()
    {
        await this.Host.CreatedAsync();
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        this.Host.Steps.Analyze = async (job, token) =>
        {
            this.Host.Clock.Advance(TimeSpan.FromSeconds(670));
            token.ThrowIfCancellationRequested();
            this.Host.Clock.Advance(TimeSpan.FromSeconds(50));
            await Task.Delay(Timeout.Infinite, token);
            return InvestigationErrors.ProcessingFailed;
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.RetryScheduled, result.Outcome);
        BackgroundJob job = await this.Host.JobAsync(JobType.AnalyzeInvestigation);
        Assert.Equal(("Jobs.ExecutionTimeout", 1, 2), (job.LastErrorCode, job.Attempts, job.MaxAttempts));
    }

    [Fact]
    public async Task Process_ShouldScheduleRetry_WhenExecutionTimeLimitIsReached()
    {
        await this.Host.CreatedAsync();
        this.Host.Steps.Collect = async token =>
        {
            this.Host.Clock.Advance(TimeSpan.FromSeconds(600));
            await Task.Delay(Timeout.Infinite, token);
            return new Success();
        };

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(ProcessingOutcome.RetryScheduled, result.Outcome);
        Assert.Equal("Jobs.ExecutionTimeout", (await this.Host.JobAsync()).LastErrorCode);
    }

    [Fact]
    public async Task Process_ShouldPropagateCancellation_WhenHostShutsDown()
    {
        await this.Host.CreatedAsync();
        using var shutdown = new CancellationTokenSource();
        this.Host.Steps.Collect = async token =>
        {
            await shutdown.CancelAsync();
            token.ThrowIfCancellationRequested();
            return new Success();
        };
        ClaimedJob job = await this.Host.ClaimedAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => this.Host.HandleJobAsync(job, CancellationToken.None, shutdown.Token));

        Assert.Equal(BackgroundJobStatus.Processing, (await this.Host.JobAsync()).Status);
    }

    [Fact]
    public async Task Process_ShouldCancel_WhenInterruptedAfterCancellationRequest()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        using var interruption = new CancellationTokenSource();
        this.Host.Steps.Collect = async token =>
        {
            await this.Host.CancelAsync(id);
            await interruption.CancelAsync();
            token.ThrowIfCancellationRequested();
            return new Success();
        };

        ProcessingResult result = await this.Host.HandleJobAsync(
            await this.Host.ClaimedAsync(),
            interruption.Token,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(BackgroundJobStatus.Cancelled, (await this.Host.JobAsync()).Status);
    }

    [Fact]
    public async Task Process_ShouldWriteNothing_WhenLeaseIsLost()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        ClaimedJob stale = await this.Host.ClaimedAsync("first");
        this.Host.Steps.Collect = async _ =>
        {
            this.Host.Clock.Advance(TestHost.Lease);
            await this.Host.ClaimedAsync("second");
            return new Success();
        };

        ProcessingResult result = await this.Host.RunJobAsync(stale);

        Assert.Equal(ProcessingOutcome.LeaseLost, result.Outcome);
        Assert.Equal(InvestigationStatus.CollectingEvidence, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(BackgroundJobStatus.Processing, (await this.Host.JobAsync()).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task Process_ShouldCancelJobAndInvestigation_WhenAccessIsRevoked(WorkspaceRole? newRole)
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.SeedAsync(new SeedMembership(
            TestHost.Alice,
            newRole is null ? TestHost.WorkspaceTwo : TestHost.WorkspaceOne,
            newRole ?? WorkspaceRole.Member
        ));

        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        BackgroundJob job = await this.Host.JobAsync();
        Assert.Equal(ProcessingOutcome.AccessRevoked, result.Outcome);
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(BackgroundJobStatus.Cancelled, job.Status);
        Assert.Equal(ProcessingDecisions.AccessRevokedCode, job.LastErrorCode);
        Assert.Equal(0, this.Host.Steps.Collections);
    }

    [Fact]
    public async Task Process_ShouldRedactStepErrorForUsers()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ =>
            Task.FromResult<Result>(Error.Failure("Steps.Failed", "Request failed: Authorization: Bearer canary-token"));

        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        InvestigationFailure failure = Assert.IsType<InvestigationFailure>((await this.Host.InvestigationAsync(id)).Failure);
        Assert.Equal("Steps.Failed", failure.Code);
        Assert.StartsWith("Request failed", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("canary-token", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Process_ShouldCancel_WhenCancelCommitsDuringCompletion()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        ClaimedJob job = await this.Host.ClaimedAsync();
        this.Host.Saves.BeforeNextSave(() => this.Host.CancelAsync(id));

        JobWriteResult result = await this.Host.WriteAsync(job, (subject, now) => ProcessingDecisions.Analyzed(subject, 1, now));

        Assert.Equal(JobWriteResult.Written(JobDispositionKind.Cancel, InvestigationStatus.Cancelled), result);
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(BackgroundJobStatus.Cancelled, (await this.Host.JobAsync(JobType.AnalyzeInvestigation)).Status);
    }

    [Fact]
    public async Task Cancel_ShouldReturnError_WhenCompletionCommitsFirst()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        ClaimedJob job = await this.Host.ClaimedAsync();
        this.Host.Saves.BeforeNextSave(() => this.Host.WriteAsync(job, (subject, now) => ProcessingDecisions.Analyzed(subject, 1, now)));

        Result<InvestigationDetails> cancel = await this.Host.CancelAsync(id);

        Assert.Equal(InvestigationErrors.CannotBeCancelled, Assert.IsType<Error>(cancel.Value));
        Assert.Equal(InvestigationStatus.Completed, (await this.Host.InvestigationAsync(id)).Status);
        Assert.Equal(BackgroundJobStatus.Completed, (await this.Host.JobAsync(JobType.AnalyzeInvestigation)).Status);
    }

    [Fact]
    public async Task Claim_ShouldPickUpJobImmediately_WhenCancelledDuringBackoff()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ => throw new TimeoutException();
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        Assert.Null(await this.Host.ClaimAsync());

        InvestigationDetails requested = Assert.IsType<InvestigationDetails>((await this.Host.CancelAsync(id)).Value);
        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.True(requested.CancellationRequested);
        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Equal(InvestigationStatus.Cancelled, (await this.Host.InvestigationAsync(id)).Status);
    }

    [Fact]
    public async Task Process_ShouldOnlyCloseJob_WhenQueuedInvestigationIsCancelled()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;

        InvestigationDetails cancelled = Assert.IsType<InvestigationDetails>((await this.Host.CancelAsync(id)).Value);
        ProcessingResult result = await this.Host.RunJobAsync(await this.Host.ClaimedAsync());

        Assert.Equal(InvestigationStatus.Cancelled, cancelled.Status);
        Assert.True(cancelled.CancellationRequested);
        Assert.Equal(ProcessingOutcome.Cancelled, result.Outcome);
        Assert.Equal(0, this.Host.Steps.Collections);
    }

    [Fact]
    public async Task Cancel_ShouldReturnError_WhenMemberIsNotCreator()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        await this.Host.SeedAsync(new SeedMembership(TestHost.Bob, TestHost.WorkspaceOne, WorkspaceRole.Member));
        this.Host.CurrentUser.UserId = TestHost.Bob;

        Result<InvestigationDetails> result = await this.Host.CancelAsync(id);

        Assert.Equal(WorkspaceErrors.AccessDenied, Assert.IsType<Error>(result.Value));
    }

    [Fact]
    public async Task Retry_ShouldCreateOneJob_WhenRequestsAreConcurrent()
    {
        Guid id = (await this.Host.CreatedAsync()).Id;
        this.Host.Steps.Collect = _ => throw new InvalidOperationException();
        await this.Host.RunJobAsync(await this.Host.ClaimedAsync());
        this.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Result<InvestigationDetails> inner = default;
        this.Host.Saves.BeforeNextSave(async () => inner = await this.Host.RetryAsync(id));

        Result<InvestigationDetails> outer = await this.Host.RetryAsync(id);

        Assert.IsType<InvestigationDetails>(inner.Value);
        Assert.Equal("Investigations.InvalidStateTransition", Assert.IsType<Error>(outer.Value).Code);
        BackgroundJob[] jobs = await this.Host.JobsAsync();
        Assert.Equal([BackgroundJobStatus.Failed, BackgroundJobStatus.Pending], jobs.Select(x => x.Status));
        Assert.Equal(TestHost.Alice, jobs[1].InitiatedByUserId);
    }
}
