namespace OpsPilot.Domain.Investigations;

public sealed class Investigation
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int ImpactMaxLength = 2000;
    public const int ServiceNameMaxLength = 200;
    public const int MaximumIntegrations = 10;

    private readonly List<InvestigationIntegration> _integrations = [];

    private Investigation()
    {
    }

    private Investigation(
        Guid workspaceId,
        Guid createdByUserId,
        string title,
        string? description,
        TimeRange timeRange,
        IEnumerable<Guid> integrationIds,
        string? serviceName,
        string? impact,
        DateTimeOffset now
    )
    {
        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.CreatedByUserId = createdByUserId;
        this.Title = title;
        this.Description = description;
        this.Impact = impact;
        this.TimeRange = timeRange;
        this.ServiceName = serviceName;
        this.Status = InvestigationStatus.Queued;
        this.CreatedAt = now;
        this.UpdatedAt = now;
        this._integrations.AddRange(integrationIds.Select(x => new InvestigationIntegration(workspaceId, this.Id, x)));
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid CreatedByUserId { get; }

    public string Title { get; }

    public string? Description { get; }

    public string? Impact { get; }

    public TimeRange TimeRange { get; }

    public string? ServiceName { get; }

    public InvestigationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset? CancellationRequestedAt { get; private set; }

    public InvestigationFailure? Failure { get; private set; }

    // Null means the first result.
    public int? MainResultVersion { get; private set; }

    public IReadOnlyList<InvestigationIntegration> Integrations => this._integrations;

    public static Result<Investigation> Create(
        Guid workspaceId,
        Guid createdByUserId,
        string? title,
        string? description,
        DateTimeOffset? from,
        DateTimeOffset? to,
        IReadOnlyCollection<Guid>? integrationIds,
        TimeSpan maximumTimeRange,
        DateTimeOffset now,
        string? serviceName = null,
        string? impact = null
    )
    {
        List<Error> errors = [];

        string? trimmedTitle = Text(title, TitleMaxLength, InvestigationErrors.TitleTooLong, errors);
        if (trimmedTitle is null)
        {
            errors.Add(InvestigationErrors.TitleRequired);
        }

        string? trimmedDescription = Text(description, DescriptionMaxLength, InvestigationErrors.DescriptionTooLong, errors);
        string? trimmedImpact = Text(impact, ImpactMaxLength, InvestigationErrors.ImpactTooLong, errors);

        string? trimmedServiceName = string.IsNullOrWhiteSpace(serviceName) ? null : serviceName.Trim();
        if (trimmedServiceName?.Length > ServiceNameMaxLength)
        {
            errors.Add(InvestigationErrors.ServiceNameTooLong);
        }
        else if (trimmedServiceName?.Any(char.IsControl) == true)
        {
            errors.Add(InvestigationErrors.InvalidServiceName);
        }

        Result<TimeRange> timeRange = from is { } start && to is { } end
            ? TimeRange.Create(start, end, maximumTimeRange)
            : InvestigationErrors.TimeRangeRequired;
        if (timeRange is Error timeRangeError)
        {
            errors.Add(timeRangeError);
        }
        else if (from > now)
        {
            errors.Add(InvestigationErrors.TimeRangeInFuture);
        }

        Guid[] integrations = [.. (integrationIds ?? []).Distinct().Order()];
        if (integrations.Length == 0)
        {
            errors.Add(InvestigationErrors.IntegrationsRequired);
        }
        else if (integrations.Length > MaximumIntegrations)
        {
            errors.Add(InvestigationErrors.TooManyIntegrations);
        }

        if (errors.Count > 0 || trimmedTitle is null || timeRange is not TimeRange validTimeRange)
        {
            return new ValidationError([.. errors]);
        }

        return new Investigation(
            workspaceId,
            createdByUserId,
            trimmedTitle,
            trimmedDescription,
            validTimeRange,
            integrations,
            trimmedServiceName,
            trimmedImpact,
            now
        );
    }

    private static string? Text(string? value, int maximumLength, Error tooLong, List<Error> errors)
    {
        string? text = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (text?.Length > maximumLength)
        {
            errors.Add(tooLong);
        }

        if (text?.Contains('\0') == true && !errors.Contains(InvestigationErrors.InvalidText))
        {
            errors.Add(InvestigationErrors.InvalidText);
        }

        return text;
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

    public Result Fail(InvestigationFailure failure, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(failure);

        Result result = this.TransitionTo(InvestigationStatus.Failed, now);
        if (result is Success)
        {
            this.Failure = failure;
        }

        return result;
    }

    public Result Cancel(DateTimeOffset now)
    {
        return this.TransitionTo(InvestigationStatus.Cancelled, now);
    }

    public Result RequestCancellation(DateTimeOffset now)
    {
        if (this.Status is InvestigationStatus.Draft or InvestigationStatus.Queued)
        {
            this.CancellationRequestedAt ??= now;
            return this.Cancel(now);
        }

        if (this.Status is not (InvestigationStatus.CollectingEvidence or InvestigationStatus.Analyzing))
        {
            return InvestigationErrors.CannotBeCancelled;
        }

        if (this.CancellationRequestedAt is null)
        {
            this.CancellationRequestedAt = now;
            this.UpdatedAt = now;
        }

        return new Success();
    }

    public Result Retry(DateTimeOffset now)
    {
        if (this.Status != InvestigationStatus.Failed)
        {
            return InvestigationErrors.InvalidTransition(this.Status, InvestigationStatus.Queued);
        }

        Result result = this.TransitionTo(InvestigationStatus.Queued, now);
        if (result is Success)
        {
            this.Failure = null;
            this.CancellationRequestedAt = null;
            this.StartedAt = null;
        }

        return result;
    }

    // Leaves UpdatedAt alone: the evidence is kept for a time after the last change, and a choice must not extend it.
    public bool ChooseMainResult(int version)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);

        if (this.MainResultVersion == version)
        {
            return false;
        }

        this.MainResultVersion = version;

        return true;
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
