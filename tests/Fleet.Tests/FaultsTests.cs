using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.Jobs;
using Fleet.Tests.Helpers;
using Npgsql;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Fleet.Tests;

public class FaultsTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class ListSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);

        public string Text => string.Join('\n', Events.Select(e => e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private sealed class FakeFaultDialog : IFaultDialog
    {
        public List<string> Unavailable { get; } = new();

        public List<string> Unexpected { get; } = new();

        public Func<Task<bool>>? Retry { get; private set; }

        public Task ShowDatabaseUnavailable(string text, Func<Task<bool>> retry)
        {
            Unavailable.Add(text);
            Retry = retry;
            return Task.CompletedTask;
        }

        public void ShowUnexpected(string text) => Unexpected.Add(text);
    }

    private sealed class Recorder(string name, List<string> order) : IDisposable, IAsyncDisposable
    {
        public void Dispose() => order.Add("job " + name);

        public ValueTask DisposeAsync()
        {
            order.Add("store " + name);
            return ValueTask.CompletedTask;
        }
    }

    private static (Logger Log, ListSink Sink) Capture()
    {
        var sink = new ListSink();
        return (new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger(), sink);
    }

    private static FleetStoreException Unavailable(string secret) =>
        new(ErrorCode.DatabaseUnavailable, "The database is not reachable.", new InvalidOperationException(secret));

    [Fact]
    public async Task SE_3_A_database_fault_shows_the_message_with_repeat_and_the_application_goes_on()
    {
        var (log, sink) = Capture();
        var dialog = new FakeFaultDialog();
        var handler = new FaultHandler(log, dialog);

        var action = await handler.Handle(new InvalidOperationException("wrapped", Unavailable("host=secret-host")), false, () => Task.FromResult(true));

        Assert.Equal(FaultAction.Continue, action);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Error_DatabaseUnavailable), Assert.Single(dialog.Unavailable));
        Assert.Empty(dialog.Unexpected);
        Assert.True(await dialog.Retry!());
        Assert.Single(sink.Events, e => e.MessageTemplate.Text.StartsWith("db.unavailable", StringComparison.Ordinal));
        Assert.DoesNotContain("secret-host", sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SE_3_Repeat_reports_a_database_that_is_still_down()
    {
        var (log, _) = Capture();
        var dialog = new FakeFaultDialog();

        await new FaultHandler(log, dialog).Handle(Unavailable("x"), false, () => Task.FromResult(false));

        Assert.False(await dialog.Retry!());
    }

    [Fact]
    public async Task SE_3_A_database_fault_of_a_background_task_shows_nothing()
    {
        var (log, sink) = Capture();
        var dialog = new FakeFaultDialog();

        var action = await new FaultHandler(log, dialog).Handle(Unavailable("x"), true, () => Task.FromResult(true));

        Assert.Equal(FaultAction.Continue, action);
        Assert.Empty(dialog.Unavailable);
        Assert.Single(sink.Events);
    }

    [Fact]
    public void SE_3_Only_a_lost_connection_counts_as_an_unavailable_database()
    {
        Assert.True(FleetStore.IsConnectionFailure(new NpgsqlException("lost", new System.Net.Sockets.SocketException())));
        Assert.True(FleetStore.IsConnectionFailure(new InvalidOperationException("wrapped", new NpgsqlException("lost"))));
        Assert.True(FleetStore.IsConnectionFailure(new TimeoutException()));
        Assert.True(FleetStore.IsConnectionFailure(new PostgresException("down", "FATAL", "FATAL", "57P01")));
        Assert.True(FleetStore.IsConnectionFailure(new PostgresException("gone", "ERROR", "ERROR", "08006")));
        Assert.True(FleetStore.IsConnectionFailure(new PostgresException("busy", "FATAL", "FATAL", "53300")));
        Assert.False(FleetStore.IsConnectionFailure(new PostgresException("missing", "ERROR", "ERROR", "42P01")));
        Assert.False(FleetStore.IsConnectionFailure(new InvalidOperationException("other")));
    }

    [Fact]
    public async Task SE_3_A_failed_command_changes_nothing_and_the_store_keeps_working()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var car = await Seeder.Car(store);
        var category = await Seeder.Cat(store);
        await db.ExecuteAsync("ALTER TABLE status_changes RENAME TO status_changes_away");

        await Assert.ThrowsAnyAsync<Exception>(() => Seeder.Add(store, car, category, Start));
        await db.ExecuteAsync("ALTER TABLE status_changes_away RENAME TO status_changes");

        Assert.Equal(0, (await store.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Total);
        Assert.Equal(0, await store.CountUsers());
        await Seeder.Add(store, car, category, Start);
        Assert.Equal(1, (await store.ListRequests(new RequestFilter(null, false, null, null, null, 1))).Total);
    }

    [Fact]
    public async Task SE_3_A_cut_connection_makes_the_store_report_an_unavailable_database_and_the_store_works_again_without_a_restart()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await store.CountUsers();

        // The connection that cuts is an administrator one from another pool: through the store's own pool it would borrow the very connection it has to cut.
        await using (var admin = new NpgsqlConnection(db.AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var cut = new NpgsqlCommand("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE application_name = @name", admin);
            cut.Parameters.AddWithValue("name", db.Schema);
            await cut.ExecuteNonQueryAsync();
        }

        var failures = 0;
        var recovered = false;
        for (var attempt = 0; attempt < 20 && !recovered; attempt++)
        {
            try
            {
                Assert.Equal(0, await store.CountUsers());
                recovered = true;
            }
            catch (FleetStoreException e)
            {
                Assert.Equal(ErrorCode.DatabaseUnavailable, e.Code);
                failures++;
            }
        }

        Assert.True(failures >= 1);
        Assert.True(recovered);
        Assert.True(await store.Ping());
    }

    [Fact]
    public async Task SE_4_An_unexpected_exception_of_a_window_shows_a_short_text_writes_the_log_and_closes_the_application()
    {
        var (log, sink) = Capture();
        var dialog = new FakeFaultDialog();

        var action = await new FaultHandler(log, dialog).Handle(new InvalidOperationException("C:\\secret\\path.json at Fleet.App.Stack"), false, () => Task.FromResult(true));

        Assert.Equal(FaultAction.Shutdown, action);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Fault_Unexpected), Assert.Single(dialog.Unexpected));
        var error = Assert.Single(sink.Events, e => e.Level == LogEventLevel.Error);
        Assert.Equal("InvalidOperationException", error.Properties["ExceptionType"].ToString().Trim('"'));
        Assert.DoesNotContain("secret", sink.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", dialog.Unexpected[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task SE_4_An_unexpected_exception_of_a_background_task_is_logged_and_the_application_stays_open()
    {
        var (log, sink) = Capture();
        var dialog = new FakeFaultDialog();

        var action = await new FaultHandler(log, dialog).Handle(new InvalidOperationException("x"), true, () => Task.FromResult(true));

        Assert.Equal(FaultAction.Continue, action);
        Assert.Empty(dialog.Unexpected);
        Assert.Single(sink.Events, e => e.Level == LogEventLevel.Error);
    }

    [Fact]
    public async Task SE_4_A_failing_tick_ends_in_the_log_and_not_in_the_application()
    {
        var (log, sink) = Capture();

        await Background.Run("job", () => Task.FromException(new InvalidOperationException("secret value")), log);
        await Background.Run("job", () => throw new InvalidOperationException("secret value"), log);
        await Background.Run("fine", () => Task.CompletedTask, log);

        Assert.Equal(2, sink.Events.Count(e => e.Level == LogEventLevel.Error));
        Assert.DoesNotContain("secret", sink.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SE_4_A_timer_of_a_background_job_survives_a_failing_tick()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var time = new ManualTimeProvider();
        var job = new StaleJob(store, new AppState { Settings = null, Store = store }, new FakeClock(Start), time);
        job.Start();

        time.Fire();
        time.Fire();
        await Task.Delay(100);

        Assert.Equal(1, time.Created);
        job.Dispose();
    }

    [Fact]
    public async Task SE_5_A_sheet_failure_is_recorded_for_the_import_window_and_the_next_tick_tries_again()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var source = new FakeSheetSource { Failure = ErrorCode.SheetUnavailable };
        source.Values = new IReadOnlyList<object?>[]
        {
            new object?[] { SheetHeaders.Defaults.Timestamp, SheetHeaders.Defaults.Vehicle, SheetHeaders.Defaults.Category, SheetHeaders.Defaults.Description, SheetHeaders.Defaults.Urgency },
        };
        var state = new AppState { Settings = Builders.ValidSettings() with { ImportAutoMinutes = 5 }, Store = store };
        var clock = new FakeClock(Start);
        var time = new ManualTimeProvider();
        var job = new ImportJob(new ImportService(source, store, state, clock), state, new Session(), clock, time);
        job.Start();

        time.Fire();
        await WaitFor(async () => (await store.ListImportRuns(10)).Count == 1);
        source.Failure = null;
        time.Fire();
        await WaitFor(async () => (await store.ListImportRuns(10)).Count == 2);

        var runs = await store.ListImportRuns(10);
        Assert.Equal(2, runs.Count);
        Assert.Contains(runs, r => r.ErrorCode == Fleet.Core.ErrorCode.SheetUnavailable);
        Assert.Contains(runs, r => r.ErrorCode is null);
        job.Dispose();
    }

    [Fact]
    public async Task SE_11_Leaving_stops_the_timers_first_and_then_closes_the_store()
    {
        var order = new List<string>();
        var first = new Recorder("one", order);
        var second = new Recorder("two", order);

        await AppShutdown.Run(new IDisposable[] { first, second }, new Recorder("db", order));

        Assert.Equal(new[] { "job one", "job two", "store db" }, order);
        await AppShutdown.Run(Array.Empty<IDisposable>(), null);
    }

    [Fact]
    public async Task SE_11_The_jobs_of_a_closed_window_stop_their_timers()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var time = new ManualTimeProvider();
        var job = new StaleJob(store, new AppState { Settings = Builders.ValidSettings(), Store = store }, new FakeClock(Start), time);
        job.Start();

        await AppShutdown.Run(new IDisposable[] { job }, store);

        Assert.True(time.Disposed);
    }

    private static async Task WaitFor(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 250 && !await condition(); i++)
        {
            await Task.Delay(20);
        }
    }
}
