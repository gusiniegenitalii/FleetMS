using Fleet.Data;
using Fleet.Presentation.ViewModels;

namespace Fleet.Presentation.Jobs;

// Asks for the unread count twice a minute and shows it in the menu while the main window is open.
public sealed class NotificationPoller : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private readonly IFleetStore _store;
    private readonly Session _session;
    private readonly ShellViewModel _shell;
    private readonly TimeProvider _time;
    private ITimer? _timer;

    public NotificationPoller(IFleetStore store, Session session, ShellViewModel shell, TimeProvider time)
    {
        _store = store;
        _session = session;
        _shell = shell;
        _time = time;
    }

    public void Start()
    {
        if (_timer is not null)
        {
            return;
        }

        _timer = _time.CreateTimer(_ => _ = Background.Run("notifications", Tick), null, Interval, Interval);
    }

    // A database failure leaves the number as it was; the next tick asks again.
    public async Task Tick()
    {
        if (_session.User is not { } user)
        {
            return;
        }

        try
        {
            _shell.SetUnreadCount(await _store.CountUnread(user.Id));
        }
        catch (Exception e) when (ImportService.IsStoreFailure(e))
        {
            // Nothing to show; the menu keeps the last number.
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
