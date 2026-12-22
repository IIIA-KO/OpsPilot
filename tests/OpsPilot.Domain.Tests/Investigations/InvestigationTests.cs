using OpsPilot.Domain.Investigations;

namespace OpsPilot.Domain.Tests.Investigations;

public sealed class InvestigationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);
    private static readonly TimeSpan MaximumRange = TimeSpan.FromHours(24);

    [Fact]
    public void Create_starts_queued_with_trimmed_values_and_timestamps()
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
    public void Create_stores_blank_description_as_null()
    {
        Assert.Null(CreateValid(description: "   ").Description);
    }

    [Theory]
    [InlineData(null, "Investigations.TitleRequired")]
    [InlineData("   ", "Investigations.TitleRequired")]
    public void Create_rejects_missing_title(string? title, string expectedCode)
    {
        Assert.Contains(expectedCode, Codes(Create(title: title)));
    }

    [Fact]
    public void Create_accepts_title_at_maximum_length_and_rejects_one_more()
    {
        Assert.IsType<Investigation>(Create(title: new string('a', Investigation.TitleMaxLength)).Value);
        Assert.Contains("Investigations.TitleTooLong", Codes(Create(title: new string('a', Investigation.TitleMaxLength + 1))));
    }

    [Fact]
    public void Create_rejects_description_over_maximum_length()
    {
        Assert.Contains(
            "Investigations.DescriptionTooLong",
            Codes(Create(description: new string('a', Investigation.DescriptionMaxLength + 1)))
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void Create_rejects_time_range_whose_start_does_not_precede_its_end(int minutes)
    {
        Assert.Contains("Investigations.InvalidTimeRange", Codes(Create("t", null, Now, Now.AddMinutes(minutes))));
    }

    [Fact]
    public void Create_accepts_the_maximum_range_and_rejects_one_more_second()
    {
        Assert.IsType<Investigation>(Create("t", null, Now.Add(-MaximumRange), Now).Value);
        Assert.Contains(
            "Investigations.TimeRangeTooLong",
            Codes(Create("t", null, Now.Add(-MaximumRange).AddSeconds(-1), Now))
        );
    }

    [Fact]
    public void Create_requires_both_ends_of_the_time_range()
    {
        Assert.Contains("Investigations.TimeRangeRequired", Codes(Create("t", null, null, Now)));
        Assert.Contains("Investigations.TimeRangeRequired", Codes(Create("t", null, Now.AddHours(-1), null)));
    }

    [Fact]
    public void Create_reports_every_invalid_field_at_once()
    {
        string[] codes = Codes(Create("", new string('a', 2001), Now, Now));

        Assert.Equal(["Investigations.TitleRequired", "Investigations.DescriptionTooLong", "Investigations.InvalidTimeRange"], codes);
    }

    [Fact]
    public void Create_normalizes_the_time_range_to_utc()
    {
        var offset = TimeSpan.FromHours(2);
        Investigation investigation = CreateValid(from: new DateTimeOffset(2026, 12, 20, 15, 0, 0, offset), to: new DateTimeOffset(2026, 12, 20, 16, 0, 0, offset));

        Assert.Equal(TimeSpan.Zero, investigation.TimeRange.From.Offset);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 13, 0, 0, TimeSpan.Zero), investigation.TimeRange.From);
    }

    [Fact]
    public void Happy_path_sets_started_and_completed_timestamps()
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
    public void Completed_investigation_cannot_return_to_analysis()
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
    public void Cancelled_investigation_cannot_be_retried()
    {
        Investigation investigation = CreateValid();
        investigation.Cancel(Now);

        Assert.IsType<Error>(investigation.Retry(Now).Value);
        Assert.Equal(InvestigationStatus.Cancelled, investigation.Status);
    }

    [Fact]
    public void Failed_investigation_can_be_retried_and_keeps_its_first_start_time()
    {
        Investigation investigation = CreateValid();
        investigation.StartEvidenceCollection(Now.AddMinutes(1));
        investigation.Fail(Now.AddMinutes(2));

        Assert.IsType<Success>(investigation.Retry(Now.AddMinutes(3)).Value);
        Assert.IsType<Success>(investigation.StartEvidenceCollection(Now.AddMinutes(4)).Value);

        Assert.Equal(Now.AddMinutes(1), investigation.StartedAt);
    }

    private static Result<Investigation> Create(string? title = "High API latency", string? description = null) =>
        Create(title, description, Now.AddHours(-1), Now);

    private static Result<Investigation> Create(
        string? title,
        string? description,
        DateTimeOffset? from,
        DateTimeOffset? to
    ) => Investigation.Create(Guid.NewGuid(), Guid.NewGuid(), title, description, from, to, MaximumRange, Now);

    private static Investigation CreateValid(
        string? title = "High API latency",
        string? description = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null
    ) => Assert.IsType<Investigation>(Create(title, description, from ?? Now.AddHours(-1), to ?? Now).Value);

    private static string[] Codes(Result<Investigation> result) =>
        [.. Assert.IsType<ValidationError>(result.Value).Errors.Select(e => e.Code)];
}
