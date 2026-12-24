namespace OpsPilot.Worker.Jobs;

internal sealed class JobLoopHeartbeat
{
    private readonly TimeProvider _timeProvider;
    private long _lastBeat;

    public JobLoopHeartbeat(TimeProvider timeProvider)
    {
        this._timeProvider = timeProvider;
        this._lastBeat = timeProvider.GetTimestamp();
    }

    public TimeSpan Age => this._timeProvider.GetElapsedTime(Volatile.Read(ref this._lastBeat));

    public void Beat() => Volatile.Write(ref this._lastBeat, this._timeProvider.GetTimestamp());
}
