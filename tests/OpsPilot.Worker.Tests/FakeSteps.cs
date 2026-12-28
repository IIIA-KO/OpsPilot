using System.Collections.Concurrent;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Testing;

namespace OpsPilot.Worker.Tests;

internal sealed class FakeSteps : IInvestigationSteps
{
    private int _active;
    private int _maximumActive;

    public Func<InvestigationDetails, CancellationToken, Task<Result>> Collect { get; set; } = Succeed;

    public ConcurrentQueue<Guid> Collected { get; } = new();

    public int Active => Volatile.Read(ref this._active);

    public int MaximumActive => Volatile.Read(ref this._maximumActive);

    public async Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        this.Collected.Enqueue(investigation.Id);
        int active = Interlocked.Increment(ref this._active);
        int seen;
        while (active > (seen = Volatile.Read(ref this._maximumActive)))
        {
            Interlocked.CompareExchange(ref this._maximumActive, active, seen);
        }

        try
        {
            return await this.Collect(investigation, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref this._active);
        }
    }

    public Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    ) => Task.FromResult<Result<InvestigationResult>>(
        StubAIProvider.Result(investigation.WorkspaceId, investigation.Id, DateTimeOffset.UtcNow));

    public static Task<Result> Succeed(InvestigationDetails investigation, CancellationToken cancellationToken) =>
        Task.FromResult<Result>(new Success());
}
