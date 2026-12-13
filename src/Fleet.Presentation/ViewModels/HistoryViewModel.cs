using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

public sealed record VehicleOption(string Title, long? Id);

public sealed record PeriodOption(string Title, int? Days);

public sealed record ScopeOption(string Title, bool FinishedOnly);

// A row of the history table with its texts ready to show.
public sealed record HistoryListItem(string VehicleText, string CategoryName, string Preview, string DurationText, RequestStatus Status);

// The fault history: filters, the table with pages, and the repeating pairs of the chosen filter.
public sealed class HistoryViewModel : ViewModelBase
{
    private const int PreviewLength = 80;
    private const int RepeatRowLimit = 5000;

    // The most rows one CSV file may hold.
    public const int DefaultExportRowLimit = 50_000;

    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly IFileSaver _saver;
    private readonly int _exportRowLimit;
    private string _errorText = string.Empty;
    private string _statusText = string.Empty;
    private VehicleOption _vehicle;
    private CategoryOption _category;
    private PeriodOption _period;
    private ScopeOption _scope;
    private int _pageNumber = 1;
    private int _pageCount = 1;
    private string _emptyText = string.Empty;
    private string _repeatsEmptyText = string.Empty;
    private bool _isBusy;
    private bool _reloadRequested;

    public HistoryViewModel(Session session, AppState state, IFleetStore store, IClock clock, IFileSaver saver, int exportRowLimit = DefaultExportRowLimit)
    {
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _saver = saver;
        _exportRowLimit = exportRowLimit;
        PeriodOptions = new[]
        {
            new PeriodOption(Text(MessageKey.History_Period30), 30),
            new PeriodOption(Text(MessageKey.History_Period90), 90),
            new PeriodOption(Text(MessageKey.History_Period365), 365),
            new PeriodOption(Text(MessageKey.History_PeriodAll), null),
        };
        ScopeOptions = new[]
        {
            new ScopeOption(Text(MessageKey.History_ScopeFinished), true),
            new ScopeOption(Text(MessageKey.History_ScopeAll), false),
        };
        VehicleOptions.Add(new VehicleOption(Text(MessageKey.History_AnyVehicle), null));
        CategoryOptions.Add(new CategoryOption(Text(MessageKey.Requests_AnyCategory), null));
        _vehicle = VehicleOptions[0];
        _category = CategoryOptions[0];
        _period = PeriodOptions[1];
        _scope = ScopeOptions[0];
        PreviousCommand = new AsyncRelayCommand(async () => await PreviousPage(), () => PageNumber > 1);
        NextCommand = new AsyncRelayCommand(async () => await NextPage(), () => PageNumber < PageCount);
    }

    public ObservableCollection<HistoryListItem> Items { get; } = new();

    public ObservableCollection<string> Repeats { get; } = new();

    public ObservableCollection<VehicleOption> VehicleOptions { get; } = new();

    public ObservableCollection<CategoryOption> CategoryOptions { get; } = new();

    // The period and the scope come from fixed lists, never from typed text.
    public IReadOnlyList<PeriodOption> PeriodOptions { get; }

    public IReadOnlyList<ScopeOption> ScopeOptions { get; }

    public IAsyncRelayCommand PreviousCommand { get; }

    public IAsyncRelayCommand NextCommand { get; }

    public VehicleOption VehicleFilter
    {
        get => _vehicle;
        set
        {
            if (value is not null && SetProperty(ref _vehicle, value))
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

    public PeriodOption PeriodFilter
    {
        get => _period;
        set
        {
            if (value is not null && SetProperty(ref _period, value))
            {
                PageNumber = 1;
            }
        }
    }

    public ScopeOption ScopeFilter
    {
        get => _scope;
        set
        {
            if (value is not null && SetProperty(ref _scope, value))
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

    // Empty when the table has rows; otherwise says whether the history is empty or only the filters match nothing.
    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    public string RepeatsEmptyText
    {
        get => _repeatsEmptyText;
        private set => SetProperty(ref _repeatsEmptyText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    // What happened to the last export, in words.
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // Reloads the table and the repeating pairs. A request that comes while a command runs is served when it ends.
    public Task<CommandResult> Refresh()
    {
        if (_isBusy && _session.Can(PermissionAction.ViewReports))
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

    // Saves the rows of the chosen filter, in the order of the table, as a CSV file. More rows than the limit
    // give export_too_large and no file; leaving the save dialog writes nothing.
    public Task<CommandResult> ExportCsv() => Run(async () =>
    {
        var filter = new HistoryFilter(VehicleFilter.Id, CategoryFilter.Id, PeriodFilter.Days, ScopeFilter.FinishedOnly, 1);
        var rows = await _store.ExportHistory(filter, _clock.Now, _exportRowLimit + 1);
        if (rows.Count > _exportRowLimit)
        {
            ErrorText = Message(ErrorCode.ExportTooLarge);
            return CommandResult.Failed(ErrorCode.ExportTooLarge);
        }

        var result = await _saver.Save("history.csv", "CSV|*.csv", CsvWriter.Write(CsvRows(rows)));
        switch (result)
        {
            case FileSaveResult.Saved:
                StatusText = Text(MessageKey.Export_Saved);
                return CommandResult.Success;
            case FileSaveResult.Failed:
                ErrorText = Text(MessageKey.Export_SaveFailed);
                return CommandResult.Ignored;
            default:
                return CommandResult.Ignored;
        }
    });

    private static string Text(MessageKey key) => Translator.T(Locale.Ru, key);

    private IEnumerable<IReadOnlyList<string?>> CsvRows(IReadOnlyList<HistoryRow> rows)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
        yield return new[]
        {
            Text(MessageKey.Field_FleetNumber), Text(MessageKey.Field_Plate), Text(MessageKey.Requests_FilterCategory), Text(MessageKey.History_ColumnDescription),
            Text(MessageKey.Requests_FilterStatus), Text(MessageKey.RequestDetails_Created), Text(MessageKey.Export_ColumnClosed), Text(MessageKey.History_ColumnDuration),
        };
        foreach (var row in rows)
        {
            yield return new[]
            {
                row.FleetNumber,
                row.PlateNumber,
                row.CategoryName,
                row.Description,
                Text(Enum.Parse<MessageKey>("Status_" + row.Status)),
                Format.FormatInstant(row.CreatedAt, zone),
                row.ClosedAt is { } closed ? Format.FormatInstant(closed, zone) : string.Empty,
                Duration(row),
            };
        }
    }

    private void NotifyPager()
    {
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    private bool IsFiltered() =>
        VehicleFilter.Id is not null || CategoryFilter.Id is not null || !ReferenceEquals(PeriodFilter, PeriodOptions[1]) || !ReferenceEquals(ScopeFilter, ScopeOptions[0]);

    private async Task Load()
    {
        await LoadVehicles();
        await LoadCategories();
        var now = _clock.Now;
        var filter = new HistoryFilter(VehicleFilter.Id, CategoryFilter.Id, PeriodFilter.Days, ScopeFilter.FinishedOnly, PageNumber);
        var page = await _store.ListHistory(filter, now);
        PageCount = page.PageCount;
        PageNumber = page.PageNumber;
        Items.Clear();
        foreach (var row in page.Items)
        {
            Items.Add(new HistoryListItem(
                row.FleetNumber + " | " + row.PlateNumber,
                row.CategoryName,
                Fleet.Core.Text.PreviewLine(row.Description, PreviewLength),
                Duration(row),
                row.Status));
        }

        EmptyText = Items.Count > 0 ? string.Empty : Text(IsFiltered() ? MessageKey.History_EmptyFilter : MessageKey.History_EmptyList);
        await LoadRepeats(filter, now);
    }

    // Closing time minus creation time; a rejected request has no repair time.
    private static string Duration(HistoryRow row) =>
        row.Status == RequestStatus.Closed && row.ClosedAt is { } closed
            ? Format.FormatDuration(closed - row.CreatedAt, Text(MessageKey.History_DayUnit), Text(MessageKey.History_HourUnit))
            : "\u2014";

    // The pairs of vehicle and category that RepeatRule calls repeating among the rows of the filter. The rows come
    // newest first and are capped, so on an extreme history the oldest rows, outside the 90 day window, are the ones left out.
    private async Task LoadRepeats(HistoryFilter filter, Instant now)
    {
        var rows = await _store.ExportHistory(filter with { PageNumber = 1 }, now, RepeatRowLimit);
        var windowStart = RepeatRule.WindowStart(now);
        var pairs = rows
            .Where(r => r.Status != RequestStatus.Rejected && r.CreatedAt >= windowStart)
            .GroupBy(r => new { r.VehicleId, r.CategoryName, r.FleetNumber, r.PlateNumber })
            .Where(g => RepeatRule.IsRepeating(g.Count()))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.VehicleId).ThenBy(g => g.Key.CategoryName, StringComparer.Ordinal)
            .ToList();
        Repeats.Clear();
        foreach (var pair in pairs)
        {
            Repeats.Add(Translator.T(
                Locale.Ru,
                MessageKey.History_RepeatLine,
                ("vehicle", pair.Key.FleetNumber + " | " + pair.Key.PlateNumber),
                ("category", pair.Key.CategoryName),
                ("count", pair.Count())));
        }

        RepeatsEmptyText = Repeats.Count == 0 ? Text(MessageKey.History_NoRepeats) : string.Empty;
    }

    private async Task LoadVehicles()
    {
        foreach (var vehicle in await _store.ListVehicles(true))
        {
            var title = vehicle.FleetNumber + " | " + vehicle.PlateNumber;
            var index = VehicleOptions.ToList().FindIndex(option => option.Id == vehicle.Id);
            if (index < 0)
            {
                VehicleOptions.Add(new VehicleOption(title, vehicle.Id));
            }
            else if (VehicleOptions[index].Title != title)
            {
                var wasChosen = ReferenceEquals(VehicleOptions[index], _vehicle);
                VehicleOptions[index] = new VehicleOption(title, vehicle.Id);
                if (wasChosen)
                {
                    _vehicle = VehicleOptions[index];
                    OnPropertyChanged(nameof(VehicleFilter));
                }
            }
        }
    }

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
        if (!_session.Can(PermissionAction.ViewReports) || _isBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        StatusText = string.Empty;
        try
        {
            var result = await action();
            while (_reloadRequested)
            {
                _reloadRequested = false;
                await Load();
            }

            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
