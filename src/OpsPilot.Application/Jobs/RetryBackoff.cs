namespace OpsPilot.Application.Jobs;

public static class RetryBackoff
{
    public static TimeSpan Delay(int attempts, JobOptions options, TimeSpan? retryAfter = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);

        double seconds = options.InitialRetryDelaySeconds * Math.Pow(2, attempts - 1);

        return TimeSpan.FromSeconds(
            Math.Min(Math.Max(seconds, retryAfter?.TotalSeconds ?? 0), options.MaximumRetryDelaySeconds)
        );
    }
}
