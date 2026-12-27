using OpsPilot.Application.Jobs;

namespace OpsPilot.Application.Tests.Jobs;

public sealed class RetryBackoffTests
{
    private static readonly JobOptions Options = new() { InitialRetryDelaySeconds = 5, MaximumRetryDelaySeconds = 60 };

    [Theory]
    [InlineData(1, null, 5)]
    [InlineData(1, 2, 5)]
    [InlineData(1, 42, 42)]
    [InlineData(3, 7, 20)]
    [InlineData(1, 86400, 60)]
    public void Delay_ShouldWaitTheLongerTimeUpToTheMaximum(int attempts, int? retryAfterSeconds, int expected)
    {
        TimeSpan? retryAfter = retryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;

        Assert.Equal(TimeSpan.FromSeconds(expected), RetryBackoff.Delay(attempts, Options, retryAfter));
    }
}
