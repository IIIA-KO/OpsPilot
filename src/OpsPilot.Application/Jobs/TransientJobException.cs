namespace OpsPilot.Application.Jobs;

public sealed class TransientJobException : Exception
{
    public TimeSpan? RetryAfter { get; init; }

    public TransientJobException()
    {
    }

    public TransientJobException(string message)
        : base(message)
    {
    }

    public TransientJobException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
