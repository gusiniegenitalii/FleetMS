namespace Fleet.Presentation.Jobs;

// Runs the import every import.autoMinutes minutes while the main window is open; 0 means never.
public sealed class ImportJob : IDisposable
{
    private readonly ImportService _service;
    private readonly AppState _state;
    private readonly Session _session;
    private readonly IClock _clock;
    private readonly TimeProvider _time;
    private ITimer? _timer;

    public ImportJob(ImportService service, AppState state, Session session, IClock clock, TimeProvider time)
    {
        _service = service;
        _state = state;
        _session = session;
        _clock = clock;
        _time = time;
    }

    public void Start()
    {
        var minutes = _state.Settings?.ImportAutoMinutes ?? 0;
        if (minutes <= 0 || _timer is not null)
        {
            return;
        }

        var period = TimeSpan.FromMinutes(minutes);
        _timer = _time.CreateTimer(_ => _ = Background.Run("import", Tick), null, period, period);
    }

    // One tick of the timer. A run that is still going makes the service skip this one.
    public Task Tick() => _service.Run(_session.User?.Id, _clock.Now);

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
