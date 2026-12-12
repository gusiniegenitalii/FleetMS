using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

// The import window: run the import by hand, see the result of the last run and the log of the latest runs.
public sealed class ImportViewModel : ViewModelBase
{
    private const int HistoryLimit = 50;

    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly ImportService _service;
    private string _summaryText = string.Empty;
    private string _errorText = string.Empty;
    private bool _isBusy;

    public ImportViewModel(Session session, AppState state, IFleetStore store, IClock clock, ImportService service)
    {
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _service = service;
    }

    // The problems of the last run, one text per row.
    public ObservableCollection<string> Issues { get; } = new();

    // The latest runs, newest first.
    public ObservableCollection<string> Runs { get; } = new();

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    public bool HasNoRuns => Runs.Count == 0;

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public async Task<CommandResult> Refresh()
    {
        if (!_session.Can(PermissionAction.RunImport))
        {
            return CommandResult.Ignored;
        }

        await LoadRuns();
        return CommandResult.Success;
    }

    public async Task<CommandResult> RunImport()
    {
        if (!_session.Can(PermissionAction.RunImport) || IsBusy)
        {
            return CommandResult.Ignored;
        }

        IsBusy = true;
        ErrorText = string.Empty;
        try
        {
            var summary = await _service.Run(_session.User!.Id, _clock.Now);
            if (summary is null)
            {
                // The timer is running the import: say so, a click that shows nothing looks broken.
                SummaryText = Translator.T(Locale.Ru, MessageKey.Import_AlreadyRunning);
                return CommandResult.Ignored;
            }

            Issues.Clear();
            foreach (var issue in summary.Issues)
            {
                Issues.Add(Translator.T(Locale.Ru, MessageKey.Import_Issue, ("row", issue.RowNumber), ("message", Message(issue.Code))));
            }

            SummaryText = Translator.T(
                Locale.Ru,
                MessageKey.Import_Summary,
                ("read", summary.RowsRead),
                ("imported", summary.Imported),
                ("skipped", summary.Skipped),
                ("failed", summary.Failed));
            await LoadRuns();
            if (summary.Error is { } code)
            {
                ErrorText = Message(code);
                return CommandResult.Failed(code);
            }

            return CommandResult.Success;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadRuns()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
        var runs = await _store.ListImportRuns(HistoryLimit);
        Runs.Clear();
        foreach (var run in runs)
        {
            var line = Translator.T(
                Locale.Ru,
                MessageKey.Import_RunLine,
                ("time", Format.FormatInstant(run.StartedAt, zone)),
                ("read", run.RowsRead),
                ("imported", run.Imported),
                ("skipped", run.Skipped),
                ("failed", run.Failed));
            Runs.Add(run.ErrorCode is { } code ? line + " " + Message(code) : line);
        }

        OnPropertyChanged(nameof(HasNoRuns));
    }
}
