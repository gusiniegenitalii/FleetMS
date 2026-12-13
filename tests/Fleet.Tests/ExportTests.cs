using System.Text;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class ExportTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store, long userId, int exportLimit)
        {
            _db = db;
            Store = store;
            UserId = userId;
            var session = new Session();
            session.SignIn(new User(userId, "root", "Root", Role.Mechanic, true, DateTimeOffset.UnixEpoch));
            State = new AppState { Settings = Builders.ValidSettings(), Store = store };
            Saver = new FakeFileSaver();
            History = new HistoryViewModel(session, State, store, new FakeClock(Now), Saver, exportLimit);
            Analytics = new AnalyticsViewModel(session, State, store, new FakeClock(Now), Saver);
        }

        public FleetStore Store { get; }

        public long UserId { get; }

        public AppState State { get; }

        public FakeFileSaver Saver { get; }

        public HistoryViewModel History { get; }

        public AnalyticsViewModel Analytics { get; }

        public static async Task<Rig> Create(int exportLimit = HistoryViewModel.DefaultExportRowLimit)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var userId = await Seeder.User(store);
            return new Rig(db, store, userId, exportLimit);
        }

        public async Task<long> Finished(Vehicle car, Category category, Instant created, string description)
        {
            var id = await Seeder.Add(Store, car, category, created, description);
            await Seeder.Close(Store, UserId, id, created.AddHours(5));
            return id;
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    // The text of a saved file without the byte order mark, split into rows.
    private static string[] Rows(byte[] content)
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, content[..3]);
        return Encoding.UTF8.GetString(content, 3, content.Length - 3).Split("\r\n", StringSplitOptions.None);
    }

    [Fact]
    public async Task S7_6_The_history_file_has_the_rows_and_the_order_of_the_table_for_the_same_filters()
    {
        await using var rig = await Rig.Create();
        var first = await Seeder.Car(rig.Store, "1");
        var second = await Seeder.Car(rig.Store, "2");
        var brakes = await Seeder.Cat(rig.Store, "Brakes");
        await rig.Finished(first, brakes, Now.AddDays(-30), "d30");
        await rig.Finished(first, brakes, Now.AddDays(-10), "d10");
        await rig.Finished(first, brakes, Now.AddDays(-20), "d20");
        await rig.Finished(second, brakes, Now.AddDays(-15), "other");
        await rig.Finished(first, brakes, Now.AddDays(-200), "too old");
        await rig.History.Refresh();
        rig.History.VehicleFilter = rig.History.VehicleOptions.Single(o => o.Id == first.Id);
        await rig.History.Refresh();

        var result = await rig.History.ExportCsv();

        Assert.True(result.Ok);
        var (name, filter, content) = Assert.Single(rig.Saver.Saved);
        Assert.Equal(("history.csv", "CSV|*.csv"), (name, filter));
        var rows = Rows(content);
        var data = rows[1..^1].Select(r => r.Split(';')).ToArray();
        Assert.Equal(rig.History.Items.Select(i => i.Preview).ToArray(), data.Select(r => r[3]).ToArray());
        Assert.Equal(new[] { "d10", "d20", "d30" }, data.Select(r => r[3]).ToArray());
        Assert.All(data, r => Assert.Equal(("1", "P1"), (r[0], r[1])));
        Assert.Equal(string.Empty, rows[^1]);
        Assert.Equal(T(MessageKey.Export_Saved), rig.History.StatusText);
        Assert.Equal(
            new[] { T(MessageKey.Field_FleetNumber), T(MessageKey.Field_Plate), T(MessageKey.Requests_FilterCategory), T(MessageKey.History_ColumnDescription), T(MessageKey.Requests_FilterStatus), T(MessageKey.RequestDetails_Created), T(MessageKey.Export_ColumnClosed), T(MessageKey.History_ColumnDuration) },
            rows[0].Split(';'));
    }

    [Fact]
    public async Task S7_6_The_file_holds_the_whole_filter_not_only_the_page_on_the_screen()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        for (var i = 0; i < 25; i++)
        {
            await rig.Finished(car, category, Now.AddDays(-10).AddMinutes(i), "row" + i);
        }

        await rig.History.Refresh();
        Assert.Equal(20, rig.History.Items.Count);

        await rig.History.ExportCsv();

        Assert.Equal(25, Rows(rig.Saver.Saved.Single().Content).Length - 2);
    }

    [Fact]
    public async Task S7_6_A_cell_that_looks_like_a_formula_gets_a_quote_and_special_characters_are_escaped()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store, "=1+1");
        var category = await Seeder.Cat(rig.Store);
        await rig.Finished(car, category, Now.AddDays(-5), "line one\nline; two \"quoted\" \u041F\u0440\u0438\u0432\u0435\u0442");
        await rig.Finished(car, category, Now.AddDays(-6), "=cmd|' /C calc'!A0");
        await rig.History.Refresh();

        await rig.History.ExportCsv();

        var text = Encoding.UTF8.GetString(rig.Saver.Saved.Single().Content, 3, rig.Saver.Saved.Single().Content.Length - 3);
        Assert.Contains("'=1+1;P=1+1;", text, StringComparison.Ordinal);
        Assert.Contains("\"line one\nline; two \"\"quoted\"\" \u041F\u0440\u0438\u0432\u0435\u0442\"", text, StringComparison.Ordinal);
        Assert.Contains("'=cmd|' /C calc'!A0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S7_6_More_rows_than_the_limit_give_export_too_large_and_no_file_exactly_the_limit_is_fine()
    {
        await using var rig = await Rig.Create(exportLimit: 3);
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        for (var i = 0; i < 3; i++)
        {
            await rig.Finished(car, category, Now.AddDays(-10 - i), "row" + i);
        }

        var exact = await rig.History.ExportCsv();
        Assert.True(exact.Ok);
        Assert.Single(rig.Saver.Saved);

        await rig.Finished(car, category, Now.AddDays(-20), "one too many");
        rig.Saver.Saved.Clear();
        var tooMany = await rig.History.ExportCsv();

        Assert.Equal(ErrorCode.ExportTooLarge, tooMany.Error);
        Assert.Empty(rig.Saver.Saved);
        Assert.Equal(T(MessageKey.Error_ExportTooLarge), rig.History.ErrorText);
    }

    [Fact]
    public async Task S7_6_Cancelling_the_save_writes_nothing_and_a_failed_save_shows_a_message()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await rig.Finished(car, category, Now.AddDays(-5), "x");

        rig.Saver.Answer = FileSaveResult.Cancelled;
        var cancelled = await rig.History.ExportCsv();
        Assert.False(cancelled.Ok);
        Assert.Empty(rig.Saver.Saved);
        Assert.Equal(string.Empty, rig.History.ErrorText);
        Assert.Equal(string.Empty, rig.History.StatusText);

        rig.Saver.Answer = FileSaveResult.Failed;
        var failed = await rig.History.ExportCsv();
        Assert.False(failed.Ok);
        Assert.Equal(T(MessageKey.Export_SaveFailed), rig.History.ErrorText);
        Assert.Empty(rig.Saver.Saved);
    }

    [Fact]
    public async Task S7_6_Nobody_signed_in_cannot_export()
    {
        await using var rig = await Rig.Create();
        var signedOut = new HistoryViewModel(new Session(), rig.State, rig.Store, new FakeClock(Now), rig.Saver);

        Assert.False((await signedOut.ExportCsv()).Ok);
        Assert.Empty(rig.Saver.Saved);
    }

    [Fact]
    public async Task S7_7_The_analytics_file_holds_the_same_blocks_and_the_chosen_period()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store, "31");
        var category = await Seeder.Cat(rig.Store, "=SUM(1)");
        await Seeder.Add(rig.Store, car, category, Now.AddDays(-5));
        rig.Analytics.PeriodFilter = rig.Analytics.PeriodOptions[2];
        await rig.Analytics.Refresh();

        var result = await rig.Analytics.ExportCsv();

        Assert.True(result.Ok);
        var (name, filter, content) = Assert.Single(rig.Saver.Saved);
        Assert.Equal(("analytics.csv", "CSV|*.csv"), (name, filter));
        var rows = Rows(content);
        Assert.Equal(T(MessageKey.Analytics_Title) + ";" + T(MessageKey.History_Period365), rows[0]);
        Assert.Equal(rig.Analytics.PeriodText, rows[1]);
        foreach (var block in rig.Analytics.Blocks)
        {
            Assert.Contains(block.Title, rows);
            Assert.Contains(block.LabelHeader + ";" + block.ValueHeader, rows);
        }

        Assert.Contains("'=SUM(1);1", rows);
        Assert.Contains(T(MessageKey.Analytics_NoData), rows);
        Assert.Equal(T(MessageKey.Export_Saved), rig.Analytics.StatusText);
    }

    [Fact]
    public async Task S7_7_Exporting_before_the_first_refresh_loads_the_blocks_and_a_cancel_or_failure_writes_nothing()
    {
        await using var rig = await Rig.Create();

        var first = await rig.Analytics.ExportCsv();
        Assert.True(first.Ok);
        Assert.Equal(7, rig.Analytics.Blocks.Count);

        rig.Saver.Saved.Clear();
        rig.Saver.Answer = FileSaveResult.Cancelled;
        Assert.False((await rig.Analytics.ExportCsv()).Ok);
        Assert.Empty(rig.Saver.Saved);
        Assert.Equal(string.Empty, rig.Analytics.ErrorText);

        rig.Saver.Answer = FileSaveResult.Failed;
        Assert.False((await rig.Analytics.ExportCsv()).Ok);
        Assert.Equal(T(MessageKey.Export_SaveFailed), rig.Analytics.ErrorText);
        Assert.Empty(rig.Saver.Saved);
    }
}
