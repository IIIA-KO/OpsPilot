using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Demo;

public sealed class DemoRunInvestigations
{
    private readonly ICurrentUser _currentUser;
    private readonly IIdempotencyStore _idempotencyStore;
    private readonly IInvestigationRepository _investigations;
    private readonly IDemoStore _store;
    private readonly DemoOptions _options;
    private readonly TimeProvider _timeProvider;

    public DemoRunInvestigations(
        ICurrentUser currentUser,
        IIdempotencyStore idempotencyStore,
        IInvestigationRepository investigations,
        IDemoStore store,
        DemoOptions options,
        TimeProvider timeProvider
    )
    {
        this._currentUser = currentUser;
        this._idempotencyStore = idempotencyStore;
        this._investigations = investigations;
        this._store = store;
        this._options = options;
        this._timeProvider = timeProvider;
    }

    public static string KeyOf(Guid runId) => $"demo-run-{runId}";

    // The sample shop keeps its last run until the next one, but a run whose investigation the cleanup deleted would be paid for again.
    public DemoRun? CurrentRun(DemoState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        return state.Run is { } run
            && this._timeProvider.GetUtcNow() < run.StartedAt.AddHours(this._options.KeepInvestigationsHours)
                ? run
                : null;
    }

    public async Task<Investigation?> FindAsync(Guid workspaceId, Guid runId, CancellationToken cancellationToken)
    {
        IdempotencyEntry? entry = await this._idempotencyStore.FindAsync(
            new IdempotencyScope(
                workspaceId,
                this._currentUser.UserId,
                CreateInvestigationHandler.OperationName,
                KeyOf(runId)
            ),
            cancellationToken
        );

        return entry is null
            ? null
            : await this._investigations.GetAsync(workspaceId, entry.ResourceId, cancellationToken);
    }

    public async Task<int> LeftTodayAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        int created = await this._store.CountCreatedInvestigationsAsync(
            workspaceId,
            this._timeProvider.GetUtcNow().AddHours(-24),
            cancellationToken
        );

        return Math.Max(this._options.MaximumInvestigationsPerDay - created, 0);
    }

    public async Task<DemoView> ViewAsync(Guid workspaceId, DemoState state, CancellationToken cancellationToken)
    {
        DemoRun? current = this.CurrentRun(state);
        Investigation? investigation = current is null
            ? null
            : await this.FindAsync(workspaceId, current.Id, cancellationToken);

        return new DemoView(
            DemoMode.Live,
            state with { Run = current },
            [],
            investigation?.Id,
            await this.LeftTodayAsync(workspaceId, cancellationToken)
        );
    }
}
