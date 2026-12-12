using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// One choice of the status filter: all open requests, all requests, or one group or status.
public sealed record RequestStatusOption(string Title, RequestStatus[]? Statuses, bool OpenOnly);

public sealed record UrgencyOption(string Title, Urgency? Value);

public sealed record CategoryOption(string Title, long? Id);

// A row of the request table with its texts ready to show.
public sealed record RequestListItem(long Id, string VehicleText, string CategoryName, string UrgencyText, RequestStatus Status, string CreatedText);

// The request table: filters, search, pages, and the card of the chosen request.
public sealed class RequestsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private RequestStatusOption _status;
    private UrgencyOption _urgency;
    private CategoryOption _category;
    private string _query = string.Empty;
    private int _pageNumber = 1;
    private int _pageCount = 1;
    private string _emptyText = string.Empty;
    private RequestListItem? _pendingOpen;
    private bool _isBusy;
    private bool _reloadRequested;

    public RequestsViewModel(Session session, AppState state, IFleetStore store, RequestDetailsViewModel details)
    {
        _session = session;
        _state = state;
        _store = store;
        Details = details;
        StatusOptions = BuildStatusOptions();
        _status = StatusOptions[0];
        UrgencyOptions = new[]
        {
            new UrgencyOption(Text(MessageKey.Requests_AnyUrgency), null),
            new UrgencyOption(Text(MessageKey.Urgency_Low), Urgency.Low),
            new UrgencyOption(Text(MessageKey.Urgency_Medium), Urgency.Medium),
            new UrgencyOption(Text(MessageKey.Urgency_High), Urgency.High),
        };
        _urgency = UrgencyOptions[0];
        CategoryOptions.Add(new CategoryOption(Text(MessageKey.Requests_AnyCategory), null));
        _category = CategoryOptions[0];
        PreviousCommand = new AsyncRelayCommand(async () => await PreviousPage(), () => PageNumber > 1);
        NextCommand = new AsyncRelayCommand(async () => await NextPage(), () => PageNumber < PageCount);
    }

    public RequestDetailsViewModel Details { get; }

    public ObservableCollection<RequestListItem> Items { get; } = new();

    public IReadOnlyList<RequestStatusOption> StatusOptions { get; }

    public IReadOnlyList<UrgencyOption> UrgencyOptions { get; }

    public ObservableCollection<CategoryOption> CategoryOptions { get; } = new();

    public IAsyncRelayCommand PreviousCommand { get; }

    public IAsyncRelayCommand NextCommand { get; }

    public RequestStatusOption StatusFilter
    {
        get => _status;
        set
        {
            if (value is not null && SetProperty(ref _status, value))
            {
                PageNumber = 1;
            }
        }
    }

    public UrgencyOption UrgencyFilter
    {
        get => _urgency;
        set
        {
            if (value is not null && SetProperty(ref _urgency, value))
            {
                PageNumber = 1;
            }
        }
    }

    public CategoryOption CategoryFilter
    {
        get => _category;
        set
        {
            if (value is not null && SetProperty(ref _category, value))
            {
                PageNumber = 1;
            }
        }
    }

    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value))
            {
                PageNumber = 1;
            }
        }
    }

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

    // Empty when the table has rows; otherwise says whether there are no requests at all or none for the filters.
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

    // Reloads the table with the current filters and page. A request that comes while another command runs
    // is remembered and served when that command ends.
    public Task<CommandResult> Refresh()
    {
        if (_isBusy && _session.Can(PermissionAction.ViewRequests))
        {
            _reloadRequested = true;
            return Task.FromResult(CommandResult.Ignored);
        }

        return Run(async () =>
        {
            await Load();
            return CommandResult.Success;
        });
    }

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

    // Shows the card of the chosen row. A row chosen while another command runs is remembered and opened when that
    // command ends, so the card always follows the selection.
    public Task<CommandResult> Open(RequestListItem? item)
    {
        if (item is null)
        {
            return Task.FromResult(CommandResult.Ignored);
        }

        if (_isBusy && _session.Can(PermissionAction.ViewRequests))
        {
            _pendingOpen = item;
            return Task.FromResult(CommandResult.Ignored);
        }

        return Run(async () => await Details.Load(item.Id));
    }

    private static string Text(MessageKey key) => Translator.T(Locale.Ru, key);

    private static List<RequestStatusOption> BuildStatusOptions()
    {
        var options = new List<RequestStatusOption>
        {
            new(Text(MessageKey.Requests_FilterOpen), null, true),
            new(Text(MessageKey.Requests_FilterAll), null, false),
            new(Text(MessageKey.Status_Closed), new[] { RequestStatus.Closed }, false),
            new(Text(MessageKey.Status_Rejected), new[] { RequestStatus.Rejected }, false),
        };
        foreach (var status in StatusRules.OpenStatuses)
        {
            options.Add(new RequestStatusOption(Text(Enum.Parse<MessageKey>("Status_" + status)), new[] { status }, false));
        }

        return options;
    }

    private void NotifyPager()
    {
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private bool IsFiltered() =>
        !string.IsNullOrWhiteSpace(Query) || UrgencyFilter.Value is not null || CategoryFilter.Id is not null || !ReferenceEquals(StatusFilter, StatusOptions[0]);

    private async Task Load()
    {
        await LoadCategories();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
        var filter = new RequestFilter(StatusFilter.Statuses, StatusFilter.OpenOnly, UrgencyFilter.Value, CategoryFilter.Id, Query, PageNumber);
        var page = await _store.ListRequests(filter);
        PageCount = page.PageCount;
        PageNumber = page.PageNumber;
        Items.Clear();
        foreach (var row in page.Items)
        {
            Items.Add(new RequestListItem(
                row.Id,
                row.FleetNumber + " | " + row.PlateNumber + " | " + row.Make + " " + row.Model,
                row.CategoryName,
                Text(Enum.Parse<MessageKey>("Urgency_" + row.Urgency)),
                row.Status,
                Format.FormatInstant(row.CreatedAt, zone)));
        }

        EmptyText = Items.Count > 0
            ? string.Empty
            : Text(IsFiltered() ? MessageKey.Requests_EmptyFilter : MessageKey.Requests_EmptyList);
    }

    // The category choices follow the categories in the database. Existing choices stay in place so the chosen one stays chosen.
    private async Task LoadCategories()
    {
        foreach (var category in await _store.ListCategories(true))
        {
            var index = CategoryOptions.ToList().FindIndex(option => option.Id == category.Id);
            if (index < 0)
            {
                CategoryOptions.Add(new CategoryOption(category.Name, category.Id));
            }
            else if (CategoryOptions[index].Title != category.Name)
            {
                var wasChosen = ReferenceEquals(CategoryOptions[index], _category);
                CategoryOptions[index] = new CategoryOption(category.Name, category.Id);
                if (wasChosen)
                {
                    _category = CategoryOptions[index];
                    OnPropertyChanged(nameof(CategoryFilter));
                }
            }
        }
    }

    private async Task<CommandResult> Run(Func<Task<CommandResult>> action)
    {
        if (!_session.Can(PermissionAction.ViewRequests) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        try
        {
            var result = await action();
            while (_reloadRequested)
            {
                _reloadRequested = false;
                await Load();
            }

            while (_pendingOpen is { } next)
            {
                _pendingOpen = null;
                await Details.Load(next.Id);
            }

            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
