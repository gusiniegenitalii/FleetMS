using Fleet.Core;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

public enum MenuSection
{
    Requests,
    Vehicles,
    Categories,
    History,
    Notifications,
    Analytics,
    Import,
    Users,
}

public sealed record MenuEntry(MenuSection Section, string Title);

// The main window shell: the menu shows only what the role may open, and every command checks the matrix again.
public sealed class ShellViewModel : ViewModelBase
{
    private static readonly Dictionary<MenuSection, (PermissionAction Action, MessageKey Title)> Sections =
        new()
        {
            [MenuSection.Requests] = (PermissionAction.ViewRequests, MessageKey.Menu_Requests),
            [MenuSection.Vehicles] = (PermissionAction.ViewVehicles, MessageKey.Menu_Vehicles),
            [MenuSection.Categories] = (PermissionAction.ManageCategories, MessageKey.Menu_Categories),
            [MenuSection.History] = (PermissionAction.ViewReports, MessageKey.Menu_History),
            [MenuSection.Notifications] = (PermissionAction.ViewNotifications, MessageKey.Menu_Notifications),
            [MenuSection.Analytics] = (PermissionAction.ViewReports, MessageKey.Menu_Analytics),
            [MenuSection.Import] = (PermissionAction.RunImport, MessageKey.Menu_Import),
            [MenuSection.Users] = (PermissionAction.ManageUsers, MessageKey.Menu_Users),
        };

    private readonly Session _session;
    private readonly INavigator _navigator;
    private readonly IAuditLog _audit;
    private MenuSection? _currentSection;
    private int _unreadCount;

    public ShellViewModel(Session session, INavigator navigator, IAuditLog audit)
    {
        _session = session;
        _navigator = navigator;
        _audit = audit;
    }

    public string UserName => _session.User?.DisplayName ?? string.Empty;

    public IReadOnlyList<MenuEntry> Menu => Sections
        .Where(entry => _session.Can(entry.Value.Action))
        .OrderBy(entry => entry.Key)
        .Select(entry => new MenuEntry(entry.Key, MenuTitle(entry.Key, entry.Value.Title)))
        .ToList();

    // The number of unread notifications; the menu shows it next to the entry while it is above zero.
    public int UnreadCount => _unreadCount;

    public void SetUnreadCount(int count)
    {
        if (_unreadCount == count)
        {
            return;
        }

        _unreadCount = count;
        OnPropertyChanged(nameof(UnreadCount));
        OnPropertyChanged(nameof(Menu));
        OnPropertyChanged(nameof(SelectedEntry));
    }

    private string MenuTitle(MenuSection section, MessageKey title) =>
        section == MenuSection.Notifications && _unreadCount > 0
            ? Translator.T(Locale.Ru, MessageKey.Menu_NotificationsUnread, ("count", _unreadCount))
            : Translator.T(Locale.Ru, title);

    // What the menu list binds to: choosing an entry opens its section.
    public MenuEntry? SelectedEntry
    {
        get => Menu.FirstOrDefault(e => e.Section == _currentSection);
        set
        {
            if (value is not null)
            {
                Navigate(value.Section);
            }
        }
    }

    public MenuSection? CurrentSection
    {
        get => _currentSection;
        private set => SetProperty(ref _currentSection, value);
    }

    // Opens a section the role may see; anything else is ignored.
    public bool Navigate(MenuSection section)
    {
        if (!Sections.TryGetValue(section, out var entry) || !_session.Can(entry.Action))
        {
            return false;
        }

        CurrentSection = section;
        OnPropertyChanged(nameof(SelectedEntry));
        return true;
    }

    // Clears the session, closes every window except the login one and returns to it.
    public void SignOut()
    {
        if (_session.User is { } user)
        {
            _audit.Record("logout", user.Id);
        }

        _session.SignOut();
        _unreadCount = 0;
        CurrentSection = null;
        _navigator.Show(WindowKind.Login);
        _navigator.CloseAllExcept(WindowKind.Login);
    }
}
