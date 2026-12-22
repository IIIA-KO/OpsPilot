using System.Data.Common;
using OpsPilot.Application.Jobs;

namespace OpsPilot.Application.Tests.Jobs;

public sealed class FailureClassifierTests
{
    [Fact]
    public void IsTransient_ShouldReturnTrue_WhenExceptionOrInnerExceptionIsTransient()
    {
        Assert.True(FailureClassifier.IsTransient(new TransientJobException("later")));
        Assert.True(FailureClassifier.IsTransient(new TimeoutException()));
        Assert.True(FailureClassifier.IsTransient(new FakeDbException(transient: true)));
        Assert.True(FailureClassifier.IsTransient(new InvalidOperationException("wrapped", new FakeDbException(transient: true))));
    }

    [Fact]
    public void IsTransient_ShouldReturnFalse_WhenExceptionIsPermanent()
    {
        Assert.False(FailureClassifier.IsTransient(new InvalidOperationException()));
        Assert.False(FailureClassifier.IsTransient(new FakeDbException(transient: false)));
        Assert.False(FailureClassifier.IsTransient(new OperationCanceledException()));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(20, 300)]
    public void RetryBackoff_ShouldDoubleUpToCap(int attempts, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), RetryBackoff.Delay(attempts, new JobOptions()));
    }

    [Fact]
    public void JobOptions_ShouldBeInvalid_WhenLeaseIsShorterThanHeartbeat()
    {
        Assert.True(new JobOptions().IsValid);
        Assert.False(new JobOptions { LeaseDurationSeconds = 10, HeartbeatIntervalSeconds = 10 }.IsValid);
    }

    private sealed class FakeDbException : DbException
    {
        private readonly bool _transient;

        public FakeDbException(bool transient)
        {
            this._transient = transient;
        }

        public override bool IsTransient => this._transient;
    }
}
