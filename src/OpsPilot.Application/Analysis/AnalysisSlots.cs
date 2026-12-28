using System.Collections.Concurrent;
using OpsPilot.AI.Abstractions;

namespace OpsPilot.Application.Analysis;

public sealed class AnalysisSlots : IDisposable
{
    private readonly SemaphoreSlim _slots;
    private readonly ConcurrentDictionary<Guid, bool> _testing = new();

    public AnalysisSlots(AILimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        this._slots = new SemaphoreSlim(limits.MaximumConcurrentRequests);
    }

    public Task<bool> TryTakeAsync(TimeSpan maximumWait, CancellationToken cancellationToken) =>
        this._slots.WaitAsync(maximumWait, cancellationToken);

    public void Release() => this._slots.Release();

    // One test per workspace, so that a server that never answers cannot take the slots of the others.
    public bool TryTakeForTest(Guid workspaceId)
    {
        if (!this._testing.TryAdd(workspaceId, true))
        {
            return false;
        }

        if (this._slots.Wait(TimeSpan.Zero))
        {
            return true;
        }

        this._testing.TryRemove(workspaceId, out _);

        return false;
    }

    public void ReleaseTest(Guid workspaceId)
    {
        this._testing.TryRemove(workspaceId, out _);
        this._slots.Release();
    }

    public void Dispose() => this._slots.Dispose();
}
