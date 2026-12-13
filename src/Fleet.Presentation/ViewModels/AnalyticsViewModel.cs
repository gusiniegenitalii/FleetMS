using System.Collections.ObjectModel;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation.I18n;

namespace Fleet.Presentation.ViewModels;

public sealed record AnalyticsPeriodOption(string Title, AnalyticsPeriod Value);

public sealed record StatRow(string Label, string Value);

// One table of the window: a title, the two column titles, the rows and the text shown when there are no rows.
public sealed record StatBlock(string Title, string LabelHeader, string ValueHeader, IReadOnlyList<StatRow> Rows, string EmptyText);

// The analytics window: a period from a fixed list and the blocks of numbers, each a table.
public sealed class AnalyticsViewModel : ViewModelBase
{
    private readonly Session _session;
    private readonly AppState _state;
    private readonly IFleetStore _store;
    private readonly IClock _clock;
    private readonly IFileSaver _saver;
    private AnalyticsPeriodOption _period;
    private string _periodText = string.Empty;
    private string _errorText = string.Empty;
    private string _statusText = string.Empty;
    private bool _isBusy;

    public AnalyticsViewModel(Session session, AppState state, IFleetStore store, IClock clock, IFileSaver saver)
    {
        _session = session;
        _state = state;
        _store = store;
        _clock = clock;
        _saver = saver;
        PeriodOptions = new[]
        {
            new AnalyticsPeriodOption(Text(MessageKey.History_Period30), AnalyticsPeriod.Days30),
            new AnalyticsPeriodOption(Text(MessageKey.History_Period90), AnalyticsPeriod.Days90),
            new AnalyticsPeriodOption(Text(MessageKey.History_Period365), AnalyticsPeriod.Days365),
        };
        _period = PeriodOptions[1];
    }

    // The period comes from a fixed list, never from typed text.
    public IReadOnlyList<AnalyticsPeriodOption> PeriodOptions { get; }

    public ObservableCollection<StatBlock> Blocks { get; } = new();

    public AnalyticsPeriodOption PeriodFilter
    {
        get => _period;
        set => SetProperty(ref _period, value ?? _period);
    }

    public string PeriodText
    {
        get => _periodText;
        private set => SetProperty(ref _periodText, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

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

    public Task<CommandResult> Refresh() => Run(async () =>
    {
        await Load();
        return CommandResult.Success;
    });

    // Saves the blocks on the screen as a CSV file. Leaving the save dialog writes nothing.
    public Task<CommandResult> ExportCsv() => Run(async () =>
    {
        if (Blocks.Count == 0)
        {
            await Load();
        }

        var result = await _saver.Save("analytics.csv", "CSV|*.csv", CsvWriter.Write(CsvRows()));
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

    private static string Number(long value) => Format.FormatNumber(value);

    private async Task Load()
    {
        var now = _clock.Now;
        var from = now.AddDays(-AnalyticsPeriods.Days(PeriodFilter.Value));
        var zone = TimeZoneInfo.FindSystemTimeZoneById(_state.Settings!.DisplayTimeZone);
        var report = Analytics.Compute(await _store.LoadAnalyticsInput(from, now), from, now, now, zone);
        PeriodText = Translator.T(Locale.Ru, MessageKey.Analytics_PeriodLine, ("from", Format.FormatInstant(from, zone)), ("to", Format.FormatInstant(now, zone)));
        Blocks.Clear();
        Blocks.Add(Block(
            MessageKey.Analytics_BlockFleet,
            new StatRow(Text(MessageKey.Analytics_FleetActive), Number(report.Fleet.Active)),
            new StatRow(Text(MessageKey.Analytics_FleetOk), Number(report.Fleet.Ok)),
            new StatRow(Text(MessageKey.Analytics_FleetAttention), Number(report.Fleet.Attention)),
            new StatRow(Text(MessageKey.Analytics_FleetInRepair), Number(report.Fleet.InRepair))));
        Blocks.Add(Block(
            MessageKey.Analytics_BlockRequests,
            new StatRow(Text(MessageKey.Analytics_ReqOpen), Number(report.Requests.Open)),
            new StatRow(Text(MessageKey.Analytics_ReqNew), Number(report.Requests.New)),
            new StatRow(Text(MessageKey.Analytics_ReqCreated), Number(report.Requests.CreatedInPeriod))));
        Blocks.Add(Block(MessageKey.Analytics_BlockCategories, report.Categories.Select(c => new StatRow(c.Name, Number(c.Count))).ToArray()));
        Blocks.Add(Block(MessageKey.Analytics_BlockTopVehicles, report.TopVehicles.Select(v => new StatRow(v.FleetNumber + " | " + v.PlateNumber, Number(v.Count))).ToArray()));
        Blocks.Add(Block(MessageKey.Analytics_BlockRepeating, report.Repeating.Select(r => new StatRow(r.FleetNumber + " | " + r.CategoryName, Number(r.Count))).ToArray()));
        Blocks.Add(Block(
            MessageKey.Analytics_BlockAverages,
            new StatRow(Text(MessageKey.Analytics_AvgAccept), Span(report.AverageTimeToAccept)),
            new StatRow(Text(MessageKey.Analytics_AvgRepair), Span(report.AverageRepairDuration))));
        Blocks.Add(Block(
            MessageKey.Analytics_BlockWeekly,
            report.Weekly.Select(w => new StatRow(Translator.T(Locale.Ru, MessageKey.Analytics_WeekLabel, ("year", w.IsoYear), ("week", w.IsoWeek)), Number(w.Count))).ToArray()));
    }

    // A span in days and hours; without any request that qualifies it says there is no data, not zero.
    private static string Span(TimeSpan? span) =>
        span is { } value
            ? Format.FormatDuration(value, Text(MessageKey.History_DayUnit), Text(MessageKey.History_HourUnit))
            : Text(MessageKey.Analytics_NoData);

    private static StatBlock Block(MessageKey title, params StatRow[] rows) =>
        new(Text(title), Text(MessageKey.Analytics_ColumnLabel), Text(MessageKey.Analytics_ColumnValue), rows, rows.Length == 0 ? Text(MessageKey.Analytics_NoData) : string.Empty);

    private IEnumerable<IReadOnlyList<string?>> CsvRows()
    {
        yield return new[] { Text(MessageKey.Analytics_Title), PeriodFilter.Title };
        yield return new[] { PeriodText };
        yield return Array.Empty<string?>();
        foreach (var block in Blocks)
        {
            yield return new[] { block.Title };
            yield return new[] { block.LabelHeader, block.ValueHeader };
            if (block.Rows.Count == 0)
            {
                yield return new[] { block.EmptyText };
            }

            foreach (var row in block.Rows)
            {
                yield return new[] { row.Label, row.Value };
            }

            yield return Array.Empty<string?>();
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
            return await action();
        }
        finally
        {
            IsBusy = false;
        }
    }
}
