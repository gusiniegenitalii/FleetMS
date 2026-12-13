using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.Jobs;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class ImportJobTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store, int minutes)
        {
            _db = db;
            Store = store;
            Source = new FakeSheetSource();
            Time = new ManualTimeProvider();
            var state = new AppState { Settings = Builders.ValidSettings() with { ImportAutoMinutes = minutes }, Store = store };
            var clock = new FakeClock(Start);
            Source.Values = new IReadOnlyList<object?>[]
            {
                new object?[] { SheetHeaders.Defaults.Timestamp, SheetHeaders.Defaults.Vehicle, SheetHeaders.Defaults.Category, SheetHeaders.Defaults.Description, SheetHeaders.Defaults.Urgency },
            };
            var service = new ImportService(Source, store, state, clock);
            Job = new ImportJob(service, state, new Session(), clock, Time);
        }

        public StoreFixture Db => _db;

        public FleetStore Store { get; }

        public FakeSheetSource Source { get; }

        public ManualTimeProvider Time { get; }

        public ImportJob Job { get; }

        public static async Task<Rig> Create(int minutes)
        {
            var db = await StoreFixture.Create();
            return new Rig(db, await db.OpenStore(), minutes);
        }

        public async ValueTask DisposeAsync()
        {
            Job.Dispose();
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static async Task<bool> WaitFor(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 250; i++)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    }

    [Fact]
    public async Task S3_14_The_timer_starts_with_the_period_from_the_settings_and_a_tick_runs_the_import()
    {
        await using var rig = await Rig.Create(5);

        rig.Job.Start();
        rig.Time.Fire();

        Assert.Equal(1, rig.Time.Created);
        Assert.Equal(TimeSpan.FromMinutes(5), rig.Time.Period);
        Assert.True(await WaitFor(async () => (await rig.Store.ListImportRuns(50)).Count == 1));
        Assert.Equal(1, rig.Source.Reads);
    }

    [Fact]
    public async Task S3_14_Zero_minutes_starts_no_timer()
    {
        await using var rig = await Rig.Create(0);

        rig.Job.Start();

        Assert.Equal(0, rig.Time.Created);
    }

    [Fact]
    public async Task S3_14_A_tick_while_a_run_is_going_is_skipped()
    {
        await using var rig = await Rig.Create(5);
        var release = new TaskCompletionSource();
        rig.Source.Gate = () => release.Task;

        var first = rig.Job.Tick();
        await rig.Job.Tick();

        Assert.Equal(1, rig.Source.Reads);
        release.SetResult();
        await first;
        Assert.Equal(1, rig.Source.Reads);
        Assert.Single(await rig.Store.ListImportRuns(50));
    }

    [Fact]
    public async Task S3_14_A_run_after_the_previous_one_finished_is_not_skipped()
    {
        await using var rig = await Rig.Create(5);

        await rig.Job.Tick();
        await rig.Job.Tick();

        Assert.Equal(2, rig.Source.Reads);
    }

    [Fact]
    public async Task S3_14_Stopping_the_job_stops_the_timer()
    {
        await using var rig = await Rig.Create(5);
        rig.Job.Start();

        rig.Job.Dispose();

        Assert.True(rig.Time.Disposed);
    }

    [Fact]
    public async Task S6_9_The_stale_job_runs_every_60_seconds_and_a_tick_scans_for_stale_requests()
    {
        await using var rig = await Rig.Create(5);
        var state = new AppState { Settings = Builders.ValidSettings() with { StaleHours = 1 }, Store = rig.Store };
        var time = new ManualTimeProvider();
        var job = new StaleJob(rig.Store, state, new FakeClock(Start), time);

        job.Start();
        job.Start();

        Assert.Equal(1, time.Created);
        Assert.Equal(TimeSpan.FromSeconds(60), time.Period);
        Assert.Equal(StaleJob.Interval, time.Period);
        await job.Tick();
        job.Dispose();
        Assert.True(time.Disposed);
    }

    [Fact]
    public async Task S6_9_The_poller_runs_every_30_seconds_and_stops_when_disposed()
    {
        await using var rig = await Rig.Create(5);
        var session = new Session();
        var shell = new Fleet.Presentation.ViewModels.ShellViewModel(session, new FakeNavigator(), new FakeAudit());
        var time = new ManualTimeProvider();
        var poller = new NotificationPoller(rig.Store, session, shell, time);

        poller.Start();
        poller.Start();
        await poller.Tick();

        Assert.Equal(1, time.Created);
        Assert.Equal(TimeSpan.FromSeconds(30), time.Period);
        Assert.Equal(NotificationPoller.Interval, time.Period);
        Assert.Equal(0, shell.UnreadCount);
        poller.Dispose();
        Assert.True(time.Disposed);
    }

    [Fact]
    public async Task S6_9_A_database_failure_does_not_break_a_tick_of_either_job()
    {
        await using var rig = await Rig.Create(5);
        var session = new Session();
        session.SignIn(new Fleet.Core.User(1, "mech", "Mech", Fleet.Core.Role.Mechanic, true, Start));
        var shell = new Fleet.Presentation.ViewModels.ShellViewModel(session, new FakeNavigator(), new FakeAudit());
        var state = new AppState { Settings = Builders.ValidSettings(), Store = rig.Store };
        await rig.Db.ExecuteAsync($"DROP TABLE \"{rig.Db.Schema}\".notifications");

        await new NotificationPoller(rig.Store, session, shell, new ManualTimeProvider()).Tick();
        await new StaleJob(rig.Store, state, new FakeClock(Start), new ManualTimeProvider()).Tick();

        Assert.Equal(0, shell.UnreadCount);
    }
}
