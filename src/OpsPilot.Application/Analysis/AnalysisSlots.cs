using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Jobs;

namespace OpsPilot.Application.Analysis;

public sealed class AnalysisSlots : IDisposable
{
    private readonly SemaphoreSlim _slots;
    private readonly TimeSpan _maximumWait;

    public AnalysisSlots(AIProviderOptions options, JobOptions jobs)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(jobs);

        this._slots = new SemaphoreSlim(options.MaximumConcurrentRequests);
        // Leaves enough of the job's time for the analysis and its correction.
        this._maximumWait = TimeSpan.FromSeconds(Math.Max(0, jobs.AnalysisTimeLimitSeconds - 2 * options.TimeoutSeconds));
    }

    public Task<bool> TryTakeAsync(CancellationToken cancellationToken) =>
        this._slots.WaitAsync(this._maximumWait, cancellationToken);

    public void Release() => this._slots.Release();

    public void Dispose() => this._slots.Dispose();
}
