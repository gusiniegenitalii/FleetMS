using Fleet.Data;

namespace Fleet.Presentation.Jobs;

// Looks for new requests that nobody has taken for too long, once a minute while the main window is open.
public sealed class StaleJob : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly IFleetStore _store;
    private readonly AppState _state;
    private readonly IClock _clock;
    private readonly TimeProvider _time;
    private ITimer? _timer;

    public StaleJob(IFleetStore store, AppState state, IClock clock, TimeProvider time)
    {
        _store = store;
        _state = state;
        _clock = clock;
        _time = time;
    }

    public void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        _timer = _time.CreateTimer(_ => _ = Background.Run("stale", Tick), null, Interval, Interval);
    }

    // One tick of the timer. The store makes each notification once, so a tick that overlaps another adds nothing.
    // A database failure is skipped; the next tick scans again.
    public async Task Tick()
    {
        try
        {
            await _store.ScanStale(_clock.Now, _state.Settings!.StaleHours);
        }
        catch (Exception e) when (ImportService.IsStoreFailure(e))
        {
            // Nothing was written; the next tick tries again.
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
