namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;

    public FixedTimeProvider(DateTimeOffset now)
    {
        this._now = now;
    }

    public override DateTimeOffset GetUtcNow() => this._now;
}
