using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class ImportServiceTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly SheetHeaderNames Titles = SheetHeaders.Defaults;

    // The serial of 2 August 2026, 09:00 local time.
    private static readonly double Serial = (new DateTime(2026, 8, 2) - new DateTime(1899, 12, 30)).TotalDays + (9.0 / 24);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store, Session session)
        {
            _db = db;
            Store = store;
            Session = session;
            Clock = new FakeClock(Start);
            Source = new FakeSheetSource();
            State = new AppState { Settings = Builders.ValidSettings(), Store = store };
            Service = new ImportService(Source, store, State, Clock);
            Source.Values = Sheet();
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public FakeClock Clock { get; }

        public FakeSheetSource Source { get; }

        public AppState State { get; }

        public ImportService Service { get; }

        public static async Task<Rig> Create(Role role = Role.Mechanic)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            session.SignIn((await store.CreateUser(new NewUser("root", "Root", role), "hash", Start)).Value!);
            await store.CreateCategory("Brakes");
            return new Rig(db, store, session);
        }

        // Removes the tables so that every later store call fails the way a lost database does.
        public Task BreakDatabase() => _db.ExecuteAsync($"DROP SCHEMA \"{_db.Schema}\" CASCADE");

        public async Task<Vehicle> AddCar(string number) =>
            (await Store.CreateVehicle(new VehicleInput(number, "P" + number, "Make", "Model", null, null), Start)).Value!;

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static List<IReadOnlyList<object?>> Sheet(params IReadOnlyList<object?>[] rows) =>
        new IReadOnlyList<object?>[] { new object?[] { Titles.Timestamp, Titles.Vehicle, Titles.Category, Titles.Description, Titles.Urgency, Titles.Attachment } }
            .Concat(rows)
            .ToList();

    private static object?[] Answer(string vehicle, string description = "Does not stop", string? link = null) =>
        new object?[] { Serial, vehicle, "Brakes", description, "Высокая", link };

    private static async Task<int> Total(FleetStore store) =>
        (await store.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Total;

    [Fact]
    public async Task S3_11_A_row_with_an_unknown_vehicle_is_not_loaded_and_loads_after_the_vehicle_is_created()
    {
        await using var rig = await Rig.Create();
        rig.Source.Values = Sheet(Answer("77"));

        var first = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(new[] { new RowIssue(2, ErrorCode.VehicleUnknown) }, first!.Issues);
        Assert.Equal(1, first.Failed);
        Assert.Equal(0, await Total(rig.Store));

        await rig.AddCar("77");
        var second = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(1, second!.Imported);
        Assert.Equal(0, second.Failed);
        Assert.Equal(1, await Total(rig.Store));
    }

    [Fact]
    public async Task S3_11_Rows_that_failed_never_reach_the_database_while_the_good_ones_do()
    {
        await using var rig = await Rig.Create();
        await rig.AddCar("31");
        rig.Source.Values = Sheet(Answer("31", "first"), Answer("99", "second"), Answer("31", "third"));

        var summary = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(3, summary!.RowsRead);
        Assert.Equal(2, summary.Imported);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(2, await Total(rig.Store));
    }

    [Fact]
    public async Task S3_7_A_dropped_link_loads_the_request_and_is_named_in_the_log()
    {
        await using var rig = await Rig.Create();
        await rig.AddCar("31");
        rig.Source.Values = Sheet(Answer("31", "x", "javascript:alert(1)"));

        var summary = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(1, summary!.Imported);
        Assert.Equal(0, summary.Failed);
        var run = Assert.Single(await rig.Store.ListImportRuns(50));
        Assert.Equal("2:link_dropped", run.Log);
    }

    [Fact]
    public async Task S3_12_Every_run_is_recorded_with_its_counts_and_the_error_lines()
    {
        await using var rig = await Rig.Create(Role.Admin);
        await rig.AddCar("31");
        rig.Source.Values = Sheet(Answer("31", "a"), Answer("99", "b"));
        var admin = rig.Session.User!.Id;

        await rig.Service.Run(admin, rig.Clock.Now);
        rig.Clock.Advance(TimeSpan.FromMinutes(5));
        await rig.Service.Run(admin, rig.Clock.Now);

        var runs = await rig.Store.ListImportRuns(50);
        Assert.Equal(2, runs.Count);
        var latest = runs[0];
        Assert.Equal(Start.AddMinutes(5), latest.StartedAt);
        Assert.Equal(admin, latest.UserId);
        Assert.Equal(2, latest.RowsRead);
        Assert.Equal(0, latest.Imported);
        Assert.Equal(1, latest.Skipped);
        Assert.Equal(1, latest.Failed);
        Assert.Null(latest.ErrorCode);
        Assert.Equal("3:vehicle_unknown", latest.Log);
        Assert.Equal(1, runs[1].Imported);
    }

    [Fact]
    public async Task S3_12_A_long_log_keeps_the_first_lines_that_fit_and_failed_holds_the_full_count()
    {
        await using var rig = await Rig.Create();
        rig.Source.Values = Sheet(Enumerable.Range(0, 1000).Select(i => Answer("none" + i)).ToArray());

        var summary = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(1000, summary!.Failed);
        var log = Assert.Single(await rig.Store.ListImportRuns(50)).Log!;
        Assert.True(log.Length <= 4000);
        Assert.True(log.Length > 3900);
        var lines = log.Split('\n');
        Assert.Equal("2:vehicle_unknown", lines[0]);
        Assert.Equal("3:vehicle_unknown", lines[1]);
        Assert.All(lines, line => Assert.Matches("^[0-9]+:vehicle_unknown$", line));
    }

    [Fact]
    public async Task S3_12_The_journal_gives_the_newest_runs_first_and_no_more_than_fifty()
    {
        await using var rig = await Rig.Create();

        for (var i = 0; i < 55; i++)
        {
            rig.Clock.Advance(TimeSpan.FromMinutes(1));
            await rig.Service.Run(null, rig.Clock.Now);
        }

        var runs = await rig.Store.ListImportRuns(50);
        Assert.Equal(50, runs.Count);
        Assert.Equal(Start.AddMinutes(55), runs[0].StartedAt);
        Assert.Equal(Start.AddMinutes(6), runs[^1].StartedAt);
    }

    [Theory]
    [InlineData(ErrorCode.SheetUnavailable)]
    [InlineData(ErrorCode.SheetAccessDenied)]
    public async Task S3_13_A_source_failure_is_recorded_creates_nothing_and_the_next_run_works(ErrorCode failure)
    {
        await using var rig = await Rig.Create();
        await rig.AddCar("31");
        rig.Source.Values = Sheet(Answer("31"));
        rig.Source.Failure = failure;

        var failed = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(failure, failed!.Error);
        Assert.Equal(0, await Total(rig.Store));
        var run = Assert.Single(await rig.Store.ListImportRuns(50));
        Assert.Equal(failure, run.ErrorCode);
        Assert.Equal(0, run.RowsRead);

        rig.Source.Failure = null;
        var next = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Null(next!.Error);
        Assert.Equal(1, next.Imported);
    }

    [Fact]
    public async Task S3_13_A_database_failure_in_the_middle_of_a_run_is_reported_and_does_not_throw()
    {
        await using var rig = await Rig.Create();
        rig.Source.Values = Sheet(Answer("31"));
        await rig.BreakDatabase();

        var summary = await rig.Service.Run(null, rig.Clock.Now);

        Assert.NotNull(summary!.Error);
        Assert.Equal(0, summary.Imported);
    }

    [Fact]
    public async Task S3_13_A_sheet_without_the_required_titles_is_recorded_as_headers_invalid()
    {
        await using var rig = await Rig.Create();
        rig.Source.Values = new IReadOnlyList<object?>[] { new object?[] { "nothing", "useful" } };

        var summary = await rig.Service.Run(null, rig.Clock.Now);

        Assert.Equal(ErrorCode.SheetHeadersInvalid, summary!.Error);
        Assert.Equal(ErrorCode.SheetHeadersInvalid, Assert.Single(await rig.Store.ListImportRuns(50)).ErrorCode);
        Assert.Equal(0, await Total(rig.Store));
    }

    [Fact]
    public async Task S3_15_The_import_window_model_shows_the_summary_the_issue_rows_and_the_log()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        await rig.AddCar("31");
        rig.Source.Values = Sheet(Answer("31"), Answer("99"));
        var model = new ImportViewModel(rig.Session, rig.State, rig.Store, rig.Clock, rig.Service);

        var result = await model.RunImport();

        Assert.True(result.Ok);
        Assert.False(model.IsBusy);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Import_Summary, ("read", 2), ("imported", 1), ("skipped", 0), ("failed", 1)), model.SummaryText);
        Assert.Equal(
            Translator.T(Locale.Ru, MessageKey.Import_Issue, ("row", 3), ("message", Translator.T(Locale.Ru, MessageKey.Error_VehicleUnknown))),
            Assert.Single(model.Issues));
        Assert.Single(model.Runs);
    }

    [Fact]
    public async Task S3_15_The_import_window_model_is_busy_during_a_run_and_shows_the_source_error_after_it()
    {
        await using var rig = await Rig.Create(Role.Admin);
        var release = new TaskCompletionSource();
        rig.Source.Gate = () => release.Task;
        var model = new ImportViewModel(rig.Session, rig.State, rig.Store, rig.Clock, rig.Service);

        var running = model.RunImport();
        Assert.True(model.IsBusy);
        Assert.False((await model.RunImport()).Ok);

        rig.Source.Failure = ErrorCode.SheetUnavailable;
        release.SetResult();
        var result = await running;

        Assert.False(model.IsBusy);
        Assert.Equal(ErrorCode.SheetUnavailable, result.Error);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_SheetUnavailable), model.ErrorText);
        Assert.Equal(1, rig.Source.Reads);
    }

    [Fact]
    public async Task BUG_1_A_click_while_the_timer_import_runs_says_so_instead_of_showing_nothing()
    {
        await using var rig = await Rig.Create(Role.Mechanic);
        var release = new TaskCompletionSource();
        rig.Source.Gate = () => release.Task;
        var model = new ImportViewModel(rig.Session, rig.State, rig.Store, rig.Clock, rig.Service);
        var timerRun = rig.Service.Run(null, rig.Clock.Now);

        var result = await model.RunImport();

        Assert.False(result.Ok);
        Assert.False(model.IsBusy);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Import_AlreadyRunning), model.SummaryText);
        release.SetResult();
        await timerRun;
    }

    [Fact]
    public async Task BUG_2_The_runs_list_reports_that_it_is_empty_until_a_run_is_recorded()
    {
        await using var rig = await Rig.Create(Role.Admin);
        var model = new ImportViewModel(rig.Session, rig.State, rig.Store, rig.Clock, rig.Service);

        await model.Refresh();
        Assert.True(model.HasNoRuns);

        await model.RunImport();
        Assert.False(model.HasNoRuns);
        Assert.Single(model.Runs);
    }
}
