namespace OpsPilot.Infrastructure.Persistence;

// The message is one of the migrations' own, so it is safe to show.
public sealed class MigrationRefusedException : Exception
{
    public MigrationRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
