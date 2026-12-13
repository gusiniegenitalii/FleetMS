using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// A notification with its text ready to show; an unread one says so in words.
public sealed record NotificationItem(long Id, long RequestId, string Text, string TimeText, bool IsUnread, string StateText);

// The notifications of the signed-in user, newest first, with the commands that mark them read.
public sealed class NotificationsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly ShellViewModel _shell;
    private int _pageNumber = 1;
    private int _pageCount = 1;
    private string _emptyText = string.Empty;
    private bool _isBusy;

    public NotificationsViewModel(Session session, AppState state, IFleetStore store, IClock clock, ShellViewModel shell)
    {
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _shell = shell;
        PreviousCommand = new AsyncRelayCommand(async () => await PreviousPage(), () => PageNumber > 1);
        NextCommand = new AsyncRelayCommand(async () => await NextPage(), () => PageNumber < PageCount);
    }

    public ObservableCollection<NotificationItem> Items { get; } = new();

    public IAsyncRelayCommand PreviousCommand { get; }

    public IAsyncRelayCommand NextCommand { get; }

    public int PageNumber
    {
        get => _pageNumber;
        private set
        {
            if (SetProperty(ref _pageNumber, value))
            {
                NotifyPager();
            }
        }
    }

    public int PageCount
    {
        get => _pageCount;
        private set
        {
            if (SetProperty(ref _pageCount, value))
            {
                NotifyPager();
            }
        }
    }

    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public Task<CommandResult> Refresh() => Run(async () =>
    {
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> NextPage() => Run(async () =>
    {
        if (PageNumber >= PageCount)
        {
            return CommandResult.Ignored;
        }

        PageNumber++;
        await Load();
        return CommandResult.Success;
    });

    public Task<CommandResult> PreviousPage() => Run(async () =>
    {
        if (PageNumber <= 1)
        {
            return CommandResult.Ignored;
        }

        PageNumber--;
        await Load();
        return CommandResult.Success;
    });

    // Marks one of the user's own notifications read. Marking it again changes nothing; someone else's does nothing.
    public Task<CommandResult> MarkRead(NotificationItem? item) => Run(async () =>
    {
        if (item is null)
        {
            return CommandResult.Ignored;
        }

        var result = await _store.MarkRead(_session.User!.Id, item.Id, _clock.Now);
        await Load();
        return result.Status == StoreStatus.Ok ? CommandResult.Success : CommandResult.Ignored;
    });

    public Task<CommandResult> MarkAllRead() => Run(async () =>
    {
        await _store.MarkAllRead(_session.User!.Id, _clock.Now);
        await Load();
        return CommandResult.Success;
    });

    private static string Text(MessageKey key) => Translator.T(Locale.Ru, key);

    private void NotifyPager()
    {
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private async Task Load()
    {
        var userId = _session.User!.Id;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
        var page = await _store.ListNotifications(userId, PageNumber);
        PageCount = page.PageCount;
        PageNumber = page.PageNumber;
        Items.Clear();
        foreach (var notification in page.Items)
        {
            var request = await _store.GetRequest(notification.RequestId);
            var text = Translator.T(
                Locale.Ru,
                Enum.Parse<MessageKey>("Notif_" + notification.Kind),
                ("id", notification.RequestId),
                ("vehicle", request is null ? "\u2014" : request.Vehicle.FleetNumber + " | " + request.Vehicle.PlateNumber),
                ("category", request?.Category.Name ?? "\u2014"));
            var unread = notification.ReadAt is null;
            Items.Add(new NotificationItem(
                notification.Id,
                notification.RequestId,
                text,
                Format.FormatInstant(notification.CreatedAt, zone),
                unread,
                unread ? Text(MessageKey.Notifications_New) : string.Empty));
        }

        EmptyText = Items.Count == 0 ? Text(MessageKey.Notifications_Empty) : string.Empty;
        _shell.SetUnreadCount(await _store.CountUnread(userId));
    }

    private async Task<CommandResult> Run(Func<Task<CommandResult>> action)
    {
        if (!_session.Can(PermissionAction.ViewNotifications) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        try
        {
            return await action();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
