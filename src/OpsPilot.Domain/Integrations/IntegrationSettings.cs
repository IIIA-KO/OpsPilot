namespace OpsPilot.Domain.Integrations;

public sealed record IntegrationSettings
{
    public const int ServiceLabelMaxLength = 100;
    public const string DefaultServiceLabel = "service";

    private IntegrationSettings(int timeoutSeconds, string serviceLabel)
    {
        this.TimeoutSeconds = timeoutSeconds;
        this.ServiceLabel = serviceLabel;
    }

    public int TimeoutSeconds { get; }

    public string ServiceLabel { get; }

    public static Result<IntegrationSettings> Create(
        int? timeoutSeconds,
        string? serviceLabel,
        int defaultTimeoutSeconds,
        int maximumTimeoutSeconds
    )
    {
        List<Error> errors = [];

        int timeout = timeoutSeconds ?? defaultTimeoutSeconds;
        if (timeout < 1 || timeout > maximumTimeoutSeconds)
        {
            errors.Add(IntegrationErrors.InvalidTimeout(maximumTimeoutSeconds));
        }

        string label = serviceLabel ?? DefaultServiceLabel;
        if (!IsLabelName(label))
        {
            errors.Add(IntegrationErrors.InvalidServiceLabel);
        }

        return errors.Count > 0 ? new ValidationError([.. errors]) : new IntegrationSettings(timeout, label);
    }

    private static bool IsLabelName(string label) =>
        label.Length is > 0 and <= ServiceLabelMaxLength
        && !char.IsAsciiDigit(label[0])
        && label.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');
}
