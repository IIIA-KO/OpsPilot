namespace OpsPilot.Application.Abstractions;

public enum SaveOutcome
{
    Saved = 0,
    Conflict = 1,
}

public interface IUnitOfWork
{
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken);
}
