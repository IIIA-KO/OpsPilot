namespace OpsPilot.Infrastructure.Accounts;

internal static class DetachedToken
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    // Not tied to the request: a client that disconnects must not stop a checked password from being recorded.
    public static CancellationTokenSource Create(TimeProvider timeProvider) => new(Limit, timeProvider);
}
