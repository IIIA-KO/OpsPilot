using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Tests.Jobs;

public sealed class ProcessingDecisionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);
    private static readonly JobError Error = new("Jobs.TransientFailure", "later");

    [Fact]
    public void Decisions_ShouldMoveInvestigationToCompleted()
    {
        Investigation investigation = Create();

        Assert.Equal(JobDispositionKind.Keep, ProcessingDecisions.Begin(investigation, Now).Kind);
        Assert.Equal(InvestigationStatus.CollectingEvidence, investigation.Status);
        Assert.Equal(JobDispositionKind.Keep, ProcessingDecisions.Begin(investigation, Now).Kind);
        Assert.Equal(InvestigationStatus.CollectingEvidence, investigation.Status);
        Assert.Equal(JobDispositionKind.Complete, ProcessingDecisions.EvidenceCollected(investigation, Now).Kind);
        Assert.Equal(JobDispositionKind.Complete, ProcessingDecisions.Analyzed(investigation, Now).Kind);
        Assert.Equal(InvestigationStatus.Completed, investigation.Status);
    }

    [Fact]
    public void Decisions_ShouldCancel_WhenCancellationIsRequested()
    {
        Investigation investigation = Create();
        ProcessingDecisions.Begin(investigation, Now);
        ProcessingDecisions.EvidenceCollected(investigation, Now);
        investigation.RequestCancellation(Now);

        Assert.Equal(JobDispositionKind.Cancel, ProcessingDecisions.Analyzed(investigation, Now).Kind);
        Assert.Equal(InvestigationStatus.Cancelled, investigation.Status);
    }

    [Fact]
    public void Decisions_ShouldOnlyCloseJob_WhenInvestigationIsCancelled()
    {
        Investigation investigation = Create();
        investigation.RequestCancellation(Now);

        Assert.Equal(JobDispositionKind.Cancel, ProcessingDecisions.Begin(investigation, Now).Kind);
        Assert.Equal(JobDispositionKind.Cancel, ProcessingDecisions.Exhausted(investigation, Now).Kind);
    }

    [Theory]
    [InlineData(1, JobDispositionKind.Retry, InvestigationStatus.CollectingEvidence)]
    [InlineData(3, JobDispositionKind.Fail, InvestigationStatus.Failed)]
    public void TransientFailure_ShouldRetryUntilAttemptsAreUsed(
        int attempts,
        JobDispositionKind expected,
        InvestigationStatus status
    )
    {
        Investigation investigation = Create();
        ProcessingDecisions.Begin(investigation, Now);

        JobDisposition disposition = ProcessingDecisions.TransientFailure(
            investigation,
            Job(attempts),
            Error,
            TimeSpan.FromSeconds(5),
            Now
        );

        Assert.Equal(expected, disposition.Kind);
        Assert.Equal(status, investigation.Status);
        Assert.Equal(expected == JobDispositionKind.Retry ? Now.AddSeconds(5) : null, disposition.AvailableAt);
    }

    [Fact]
    public void Exhausted_ShouldCancel_WhenCancellationIsRequested()
    {
        Investigation investigation = Create();
        ProcessingDecisions.Begin(investigation, Now);
        investigation.RequestCancellation(Now);

        JobDisposition disposition = ProcessingDecisions.Exhausted(investigation, Now);

        Assert.Equal(JobDispositionKind.Cancel, disposition.Kind);
        Assert.Null(investigation.Failure);
    }

    private static ClaimedJob Job(int attempts) =>
        new(Guid.NewGuid(), JobType.RunInvestigation, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "token", attempts, 3);

    private static Investigation Create() =>
        Assert.IsType<Investigation>(
            Investigation.Create(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "High API latency",
                null,
                Now.AddHours(-1),
                Now,
                [Guid.NewGuid()],
                TimeSpan.FromHours(24),
                Now
            ).Value
        );
}
