namespace OpsPilot.Domain;

public sealed record ThrottledError : Error
{
    public ThrottledError(Error error, TimeSpan retryAfter)
        : base(error)
    {
        this.RetryAfter = retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}
