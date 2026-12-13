namespace Fleet.Tests.Helpers;

// A time provider whose timer fires only when the test calls Fire.
public sealed class ManualTimeProvider : TimeProvider
{
    private TimerCallback? _callback;

    public int Created { get; private set; }

    public TimeSpan Period { get; private set; }

    public bool Disposed { get; private set; }

    public void Fire() => _callback!(null);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Created++;
        _callback = callback;
        Period = period;
        return new ManualTimer(this);
    }

    private sealed class ManualTimer(ManualTimeProvider owner) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() => owner.Disposed = true;

        public ValueTask DisposeAsync()
        {
            owner.Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
