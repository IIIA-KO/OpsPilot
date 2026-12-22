namespace OpsPilot.Domain.Investigations;

public sealed class Investigation
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    private Investigation(
        Guid workspaceId,
        Guid createdByUserId,
        string title,
        string? description,
        TimeRange timeRange,
        DateTimeOffset now
    )
    {
        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.CreatedByUserId = createdByUserId;
        this.Title = title;
        this.Description = description;
        this.TimeRange = timeRange;
        this.Status = InvestigationStatus.Queued;
        this.CreatedAt = now;
        this.UpdatedAt = now;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid CreatedByUserId { get; }

    public string Title { get; }

    public string? Description { get; }

    public TimeRange TimeRange { get; }

    public InvestigationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public static Result<Investigation> Create(
        Guid workspaceId,
        Guid createdByUserId,
        string? title,
        string? description,
        DateTimeOffset? from,
        DateTimeOffset? to,
        TimeSpan maximumTimeRange,
        DateTimeOffset now
    )
    {
        List<Error> errors = [];

        string trimmedTitle = title?.Trim() ?? string.Empty;
        if (trimmedTitle.Length == 0)
        {
            errors.Add(InvestigationErrors.TitleRequired);
        }
        else if (trimmedTitle.Length > TitleMaxLength)
        {
            errors.Add(InvestigationErrors.TitleTooLong);
        }

        string? trimmedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmedDescription?.Length > DescriptionMaxLength)
        {
            errors.Add(InvestigationErrors.DescriptionTooLong);
        }

        Result<TimeRange> timeRange = from is { } start && to is { } end
            ? TimeRange.Create(start, end, maximumTimeRange)
            : InvestigationErrors.TimeRangeRequired;
        if (timeRange is Error timeRangeError)
        {
            errors.Add(timeRangeError);
        }

        if (errors.Count > 0 || timeRange is not TimeRange validTimeRange)
        {
            return new ValidationError([.. errors]);
        }

        return new Investigation(workspaceId, createdByUserId, trimmedTitle, trimmedDescription, validTimeRange, now);
    }

    public Result StartEvidenceCollection(DateTimeOffset now)
    {
        Result result = this.TransitionTo(InvestigationStatus.CollectingEvidence, now);
        if (result is Success)
        {
            this.StartedAt ??= now;
        }

        return result;
    }

    public Result StartAnalysis(DateTimeOffset now)
    {
        return this.TransitionTo(InvestigationStatus.Analyzing, now);
    }

    public Result Complete(DateTimeOffset now)
    {
        Result result = this.TransitionTo(InvestigationStatus.Completed, now);
        if (result is Success)
        {
            this.CompletedAt = now;
        }

        return result;
    }

    public Result Fail(DateTimeOffset now)
    {
        return this.TransitionTo(InvestigationStatus.Failed, now);
    }

    public Result Cancel(DateTimeOffset now)
    {
        return this.TransitionTo(InvestigationStatus.Cancelled, now);
    }

    public Result Retry(DateTimeOffset now)
    {
        return this.TransitionTo(InvestigationStatus.Queued, now);
    }

    private Result TransitionTo(InvestigationStatus target, DateTimeOffset now)
    {
        if (!InvestigationTransitions.IsAllowed(this.Status, target))
        {
            return InvestigationErrors.InvalidTransition(this.Status, target);
        }

        this.Status = target;
        this.UpdatedAt = now;

        return new Success();
    }
}
