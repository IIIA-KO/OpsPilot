namespace OpsPilot.Testing;

public sealed class ControllableTimeProvider : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now;

    public ControllableTimeProvider(DateTimeOffset now)
    {
        this._now = now;
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (this._gate)
        {
            return this._now;
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => this.GetUtcNow().UtcTicks;

    public void Advance(TimeSpan duration)
    {
        ManualTimer[] due;
        lock (this._gate)
        {
            this._now += duration;
            due = [.. this._timers.Where(timer => timer.DueAt <= this._now)];
            this._timers.RemoveAll(due.Contains);
        }

        foreach (ManualTimer timer in due)
        {
            timer.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);

        return timer;
    }

    private sealed class ManualTimer : ITimer
    {
        private readonly ControllableTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;

        public ManualTimer(ControllableTimeProvider owner, TimerCallback callback, object? state)
        {
            this._owner = owner;
            this._callback = callback;
            this._state = state;
        }

        public DateTimeOffset DueAt { get; private set; }

        public void Fire() => this._callback(this._state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (this._owner._gate)
            {
                this._owner._timers.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    this.DueAt = this._owner._now + dueTime;
                    this._owner._timers.Add(this);
                }
            }

            return true;
        }

        public void Dispose() => this.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        public ValueTask DisposeAsync()
        {
            this.Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
