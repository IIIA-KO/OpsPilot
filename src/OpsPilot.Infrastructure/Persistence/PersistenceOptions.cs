namespace OpsPilot.Infrastructure.Persistence;

public sealed class PersistenceOptions
{
    public const string ConnectionStringName = "DefaultConnection";

    public string? ConnectionString { get; set; }
}
