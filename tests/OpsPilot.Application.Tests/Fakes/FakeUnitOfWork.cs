using OpsPilot.Application.Abstractions;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        this.Saves++;
        return Task.FromResult(SaveOutcome.Saved);
    }
}
