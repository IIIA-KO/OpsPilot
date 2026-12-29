using OpsPilot.Domain.Investigations;

namespace OpsPilot.Domain.Tests.Investigations;

public sealed class InvestigationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);
    private static readonly TimeSpan MaximumRange = TimeSpan.FromHours(24);

    [Fact]
    public void Create_ShouldReturnQueuedInvestigationWithTrimmedValuesAndTimestamps()
    {
        Investigation investigation = CreateValid(title: "  High API latency  ", description: "  slow  ");

        Assert.Equal(InvestigationStatus.Queued, investigation.Status);
        Assert.Equal("High API latency", investigation.Title);
        Assert.Equal("slow", investigation.Description);
        Assert.Equal(Now, investigation.CreatedAt);
        Assert.Equal(Now, investigation.UpdatedAt);
        Assert.Null(investigation.StartedAt);
        Assert.Null(investigation.CompletedAt);
        Assert.NotEqual(Guid.Empty, investigation.Id);
    }

    [Fact]
    public void Create_ShouldStoreNullDescription_WhenDescriptionIsBlank()
    {
        Assert.Null(CreateValid(description: "   ").Description);
    }

    [Theory]
    [InlineData(null, "Investigations.TitleRequired")]
    [InlineData("   ", "Investigations.TitleRequired")]
    public void Create_ShouldReturnError_WhenTitleIsMissing(string? title, string expectedCode)
    {
        Assert.Contains(expectedCode, Codes(Create(title: title)));
    }

    [Theory]
    [InlineData("API\0latency", null)]
    [InlineData("API latency", "slow\0requests")]
    public void Create_ShouldReturnError_WhenPostgreSqlCannotStoreText(string title, string? description)
    {
        Assert.Contains("Investigations.InvalidText", Codes(Create(title: title, description: description)));
    }

    [Fact]
    public void Create_ShouldAcceptTitleAtMaximumLengthAndRejectOneMore()
    {
        Assert.IsType<Investigation>(Create(title: new string('a', Investigation.TitleMaxLength)).Value);
        Assert.Contains("Investigations.TitleTooLong", Codes(Create(title: new string('a', Investigation.TitleMaxLength + 1))));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  payment-api ", "payment-api")]
    [InlineData("a\"} or up{", "a\"} or up{")]
    public void Create_ShouldTrimServiceName(string? given, string? stored)
    {
        Assert.Equal(stored, Assert.IsType<Investigation>(CreateFor(given).Value).ServiceName);
    }

    [Fact]
    public void Create_ShouldReturnError_WhenServiceNameCannotBeUsed()
    {
        Assert.IsType<Investigation>(CreateFor(new string('a', Investigation.ServiceNameMaxLength)).Value);
        Assert.Contains(
            "Investigations.ServiceNameTooLong",
            Codes(CreateFor(new string('a', Investigation.ServiceNameMaxLength + 1)))
        );
        Assert.Contains("Investigations.InvalidServiceName", Codes(CreateFor("pay\0ment")));
        Assert.Contains("Investigations.InvalidServiceName", Codes(CreateFor("pay\nment")));
    }

    [Fact]
    public void Create_ShouldReturnError_WhenDescriptionIsTooLong()
    {
        Assert.Contains(
            "Investigations.DescriptionTooLong",
            Codes(Create(description: new string('a', Investigation.DescriptionMaxLength + 1)))
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void Create_ShouldReturnError_WhenStartDoesNotPrecedeEnd(int minutes)
    {
        Assert.Contains("Investigations.InvalidTimeRange", Codes(Create("t", null, Now, Now.AddMinutes(minutes))));
    }

    [Fact]
    public void Create_ShouldAcceptMaximumRangeAndRejectOneMoreSecond()
    {
        Assert.IsType<Investigation>(Create("t", null, Now.Add(-MaximumRange), Now).Value);
        Assert.Contains(
            "Investigations.TimeRangeTooLong",
            Codes(Create("t", null, Now.Add(-MaximumRange).AddSeconds(-1), Now))
        );
    }

    [Fact]
    public void Create_ShouldReturnError_WhenEitherEndOfTimeRangeIsMissing()
    {
        Assert.Contains("Investigations.TimeRangeRequired", Codes(Create("t", null, null, Now)));
        Assert.Contains("Investigations.TimeRangeRequired", Codes(Create("t", null, Now.AddHours(-1), null)));
    }

    [Fact]
    public void Create_ShouldReportEveryError_WhenSeveralFieldsAreInvalid()
    {
        string[] codes = Codes(Create("", new string('a', 2001), Now, Now));

        Assert.Equal(["Investigations.TitleRequired", "Investigations.DescriptionTooLong", "Investigations.InvalidTimeRange"], codes);
    }

    [Fact]
    public void Create_ShouldNormalizeTimeRangeToUtc()
    {
        var offset = TimeSpan.FromHours(2);
        Investigation investigation = CreateValid(from: new DateTimeOffset(2026, 12, 20, 15, 0, 0, offset), to: new DateTimeOffset(2026, 12, 20, 16, 0, 0, offset));

        Assert.Equal(TimeSpan.Zero, investigation.TimeRange.From.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 13, 0, 0, TimeSpan.Zero), investigation.TimeRange.From);
    }

    [Fact]
    public void Lifecycle_ShouldSetStartedAndCompletedTimestamps()
    {
        Investigation investigation = CreateValid();

        Assert.IsType<Success>(investigation.StartEvidenceCollection(Now.AddMinutes(1)).Value);
        Assert.IsType<Success>(investigation.StartAnalysis(Now.AddMinutes(2)).Value);
        Assert.IsType<Success>(investigation.Complete(Now.AddMinutes(3)).Value);

        Assert.Equal(InvestigationStatus.Completed, investigation.Status);
        Assert.Equal(Now.AddMinutes(1), investigation.StartedAt);
        Assert.Equal(Now.AddMinutes(3), investigation.CompletedAt);
        Assert.Equal(Now.AddMinutes(3), investigation.UpdatedAt);
    }

    [Fact]
    public void StartAnalysis_ShouldReturnError_WhenInvestigationIsCompleted()
    {
        Investigation investigation = CreateValid();
        investigation.StartEvidenceCollection(Now);
        investigation.StartAnalysis(Now);
        investigation.Complete(Now);

        Error error = Assert.IsType<Error>(investigation.StartAnalysis(Now.AddMinutes(5)).Value);

        Assert.Equal("Investigations.InvalidStateTransition", error.Code);
        Assert.Equal(ErrorType.Conflict, error.Type);
        Assert.Equal(InvestigationStatus.Completed, investigation.Status);
        Assert.Equal(Now, investigation.UpdatedAt);
    }

    [Fact]
    public void Retry_ShouldReturnError_WhenInvestigationIsCancelled()
    {
        Investigation investigation = CreateValid();
        investigation.Cancel(Now);

        Assert.IsType<Error>(investigation.Retry(Now).Value);
        Assert.Equal(InvestigationStatus.Cancelled, investigation.Status);
    }

    [Fact]
    public void Retry_ShouldClearPreviousRun_WhenInvestigationFailed()
    {
        Investigation investigation = CreateValid();
        investigation.StartEvidenceCollection(Now.AddMinutes(1));
        investigation.RequestCancellation(Now.AddMinutes(1));
        investigation.Fail(new InvestigationFailure("Investigations.ProcessingFailed", "It failed."), Now.AddMinutes(2));

        Assert.Equal("Investigations.ProcessingFailed", investigation.Failure?.Code);

        Assert.IsType<Success>(investigation.Retry(Now.AddMinutes(3)).Value);

        Assert.Equal(InvestigationStatus.Queued, investigation.Status);
        Assert.Null(investigation.Failure);
        Assert.Null(investigation.CancellationRequestedAt);
        Assert.Null(investigation.StartedAt);
        investigation.StartEvidenceCollection(Now.AddMinutes(4));
        Assert.Equal(Now.AddMinutes(4), investigation.StartedAt);
    }

    [Fact]
    public void Retry_ShouldReturnError_WhenInvestigationDidNotFail()
    {
        Investigation investigation = CreateValid();
        investigation.StartEvidenceCollection(Now);

        Error error = Assert.IsType<Error>(investigation.Retry(Now).Value);

        Assert.Equal("Investigations.InvalidStateTransition", error.Code);
    }

    [Fact]
    public void RequestCancellation_ShouldCancelAtOnce_WhenInvestigationIsQueued()
    {
        Investigation investigation = CreateValid();

        Assert.IsType<Success>(investigation.RequestCancellation(Now.AddMinutes(1)).Value);

        Assert.Equal(InvestigationStatus.Cancelled, investigation.Status);
        Assert.Equal(Now.AddMinutes(1), investigation.CancellationRequestedAt);
    }

    [Fact]
    public void RequestCancellation_ShouldRecordFirstRequestAndKeepRunning_WhenInvestigationIsRunning()
    {
        Investigation investigation = CreateValid();
        investigation.StartEvidenceCollection(Now);

        Assert.IsType<Success>(investigation.RequestCancellation(Now.AddMinutes(1)).Value);
        Assert.IsType<Success>(investigation.RequestCancellation(Now.AddMinutes(2)).Value);

        Assert.Equal(InvestigationStatus.CollectingEvidence, investigation.Status);
        Assert.Equal(Now.AddMinutes(1), investigation.CancellationRequestedAt);
        Assert.Equal(Now.AddMinutes(1), investigation.UpdatedAt);
    }

    [Fact]
    public void RequestCancellation_ShouldReturnError_WhenInvestigationIsFinished()
    {
        Investigation investigation = CreateValid();
        investigation.Cancel(Now);

        Assert.Equal(InvestigationErrors.CannotBeCancelled, Assert.IsType<Error>(investigation.RequestCancellation(Now).Value));
    }

    [Fact]
    public void TimeRange_ShouldBeTruncatedToMicroseconds()
    {
        Investigation investigation = CreateValid(from: Now.AddHours(-1).AddTicks(7), to: Now.AddTicks(19));

        Assert.Equal(Now.AddHours(-1), investigation.TimeRange.From);
        Assert.Equal(Now.AddTicks(10), investigation.TimeRange.To);
    }

    [Fact]
    public void TimeRange_ShouldBeRejected_WhenEmptyAfterTruncation()
    {
        Assert.Contains("Investigations.InvalidTimeRange", Codes(Create("t", null, Now, Now.AddTicks(9))));
    }

    [Fact]
    public void Create_ShouldRejectRangeThatStartsInTheFuture()
    {
        Assert.Equal(
            ["Investigations.TimeRangeInFuture"],
            Codes(Create("t", null, Now.AddMinutes(1), Now.AddMinutes(2)))
        );
        Assert.IsType<Investigation>(Create("t", null, Now.AddMinutes(-1), Now.AddMinutes(2)).Value);
    }

    [Fact]
    public void InvestigationFailure_ShouldCutTextToStoredLength()
    {
        var failure = new InvestigationFailure(new string('c', 200), new string('m', 900));

        Assert.Equal(InvestigationFailure.CodeMaxLength, failure.Code.Length);
        Assert.Equal(InvestigationFailure.MessageMaxLength, failure.Message.Length);
    }

    [Fact]
    public void Create_ShouldTrimTheImpact()
    {
        Assert.Equal("Customers cannot pay", Assert.IsType<Investigation>(CreateWithImpact("  Customers cannot pay ").Value).Impact);
        Assert.Null(Assert.IsType<Investigation>(CreateWithImpact("  ").Value).Impact);
    }

    [Theory]
    [InlineData(Investigation.ImpactMaxLength + 1, 'x', "Investigations.ImpactTooLong")]
    [InlineData(1, '\0', "Investigations.InvalidText")]
    public void Create_ShouldRefuseTheImpact_WhenTooLongOrNotStorable(int length, char character, string code)
    {
        Assert.Equal([code], Codes(CreateWithImpact(new string(character, length))));
    }

    private static Result<Investigation> CreateWithImpact(string impact) =>
        Investigation.Create(
            Guid.NewGuid(), Guid.NewGuid(), "Payments fail", null, Now.AddHours(-1), Now, [Guid.NewGuid()], MaximumRange, Now, impact: impact);

    private static Result<Investigation> Create(string? title = "High API latency", string? description = null) =>
        Create(title, description, Now.AddHours(-1), Now);

    private static Result<Investigation> Create(
        string? title,
        string? description,
        DateTimeOffset? from,
        DateTimeOffset? to
    ) => Investigation.Create(Guid.NewGuid(), Guid.NewGuid(), title, description, from, to, [Guid.NewGuid()], MaximumRange, Now);

    private static Investigation CreateValid(
        string? title = "High API latency",
        string? description = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null
    ) => Assert.IsType<Investigation>(Create(title, description, from ?? Now.AddHours(-1), to ?? Now).Value);

    private static string[] Codes(Result<Investigation> result) =>
        [.. Assert.IsType<ValidationError>(result.Value).Errors.Select(e => e.Code)];

    private static Result<Investigation> CreateFor(string? serviceName) =>
        Investigation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "High API latency",
            null,
            Now.AddHours(-1),
            Now,
            [Guid.NewGuid()],
            MaximumRange,
            Now,
            serviceName
        );
}
