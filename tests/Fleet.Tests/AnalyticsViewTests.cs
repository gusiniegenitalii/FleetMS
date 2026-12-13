using System.Globalization;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class AnalyticsViewTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store, Session session, long userId)
        {
            _db = db;
            Store = store;
            Session = session;
            UserId = userId;
            State = new AppState { Settings = Builders.ValidSettings(), Store = store };
            Saver = new FakeFileSaver();
            Analytics = new AnalyticsViewModel(session, State, store, new FakeClock(Now), Saver);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public long UserId { get; }

        public AppState State { get; }

        public FakeFileSaver Saver { get; }

        public AnalyticsViewModel Analytics { get; }

        public static async Task<Rig> Create(Role role = Role.Mechanic)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            var user = (await store.CreateUser(new NewUser("root", "Root", role), "hash", Now)).Value!;
            session.SignIn(user);
            return new Rig(db, store, session, user.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    private static string Value(StatBlock block, string label) => block.Rows.Single(r => r.Label == label).Value;

    [Theory]
    [InlineData(Role.Mechanic)]
    [InlineData(Role.Admin)]
    public async Task S7_2_Mechanic_and_admin_open_the_window_and_the_period_defaults_to_90_days(Role role)
    {
        await using var rig = await Rig.Create(role);

        var result = await rig.Analytics.Refresh();

        Assert.True(result.Ok);
        Assert.Equal(AnalyticsPeriod.Days90, rig.Analytics.PeriodFilter.Value);
        Assert.Equal(new[] { AnalyticsPeriod.Days30, AnalyticsPeriod.Days90, AnalyticsPeriod.Days365 }, rig.Analytics.PeriodOptions.Select(o => o.Value).ToArray());
        Assert.Equal(new[] { T(MessageKey.History_Period30), T(MessageKey.History_Period90), T(MessageKey.History_Period365) }, rig.Analytics.PeriodOptions.Select(o => o.Title).ToArray());
    }

    [Fact]
    public async Task S7_2_Nobody_signed_in_gets_nothing_and_clearing_the_period_keeps_the_choice()
    {
        await using var rig = await Rig.Create();
        var signedOut = new AnalyticsViewModel(new Session(), rig.State, rig.Store, new FakeClock(Now), rig.Saver);

        Assert.False((await signedOut.Refresh()).Ok);
        Assert.Empty(signedOut.Blocks);
        Assert.False((await signedOut.ExportCsv()).Ok);

        rig.Analytics.PeriodFilter = rig.Analytics.PeriodOptions[2];
        rig.Analytics.PeriodFilter = null!;
        Assert.Equal(AnalyticsPeriod.Days365, rig.Analytics.PeriodFilter.Value);
    }

    [Fact]
    public async Task S7_3_With_no_data_the_lists_say_there_is_no_data_and_the_averages_do_not_show_zero()
    {
        await using var rig = await Rig.Create();

        await rig.Analytics.Refresh();

        var blocks = rig.Analytics.Blocks;
        Assert.Equal(
            new[]
            {
                T(MessageKey.Analytics_BlockFleet), T(MessageKey.Analytics_BlockRequests), T(MessageKey.Analytics_BlockCategories), T(MessageKey.Analytics_BlockTopVehicles),
                T(MessageKey.Analytics_BlockRepeating), T(MessageKey.Analytics_BlockAverages), T(MessageKey.Analytics_BlockWeekly),
            },
            blocks.Select(b => b.Title).ToArray());
        Assert.All(blocks, b => Assert.Equal((T(MessageKey.Analytics_ColumnLabel), T(MessageKey.Analytics_ColumnValue)), (b.LabelHeader, b.ValueHeader)));
        foreach (var block in blocks.Where(b => b.Title is var t && (t == T(MessageKey.Analytics_BlockCategories) || t == T(MessageKey.Analytics_BlockTopVehicles) || t == T(MessageKey.Analytics_BlockRepeating) || t == T(MessageKey.Analytics_BlockWeekly))))
        {
            Assert.Empty(block.Rows);
            Assert.Equal(T(MessageKey.Analytics_NoData), block.EmptyText);
        }

        var averages = blocks.Single(b => b.Title == T(MessageKey.Analytics_BlockAverages));
        Assert.All(averages.Rows, r => Assert.Equal(T(MessageKey.Analytics_NoData), r.Value));
        Assert.All(blocks.Single(b => b.Title == T(MessageKey.Analytics_BlockFleet)).Rows, r => Assert.Equal("0", r.Value));
    }

    [Fact]
    public async Task S7_3_Every_block_is_a_table_with_the_numbers_of_the_data()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store, "Brakes");
        var first = await Seeder.Car(rig.Store, "1");
        var second = await Seeder.Car(rig.Store, "2");
        var third = await Seeder.Car(rig.Store, "3");
        await Seeder.Car(rig.Store, "4");
        var created1 = Now.AddDays(-10);
        var created2 = Now.AddDays(-5);
        var created3 = Now.AddDays(-3);
        var r1 = await Seeder.Add(rig.Store, first, category, created1);
        await Seeder.Add(rig.Store, second, category, created2);
        var r3 = await Seeder.Add(rig.Store, third, category, created3);
        await Seeder.Move(rig.Store, rig.UserId, r1, created1.AddHours(2), RequestStatus.Accepted);
        await Seeder.Move(rig.Store, rig.UserId, r1, created1.AddHours(3), RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair);
        await Seeder.Move(rig.Store, rig.UserId, r1, created1.AddHours(8), RequestStatus.Checking);
        await Seeder.Move(rig.Store, rig.UserId, r3, created3.AddHours(2), RequestStatus.Accepted);
        await Seeder.Move(rig.Store, rig.UserId, r3, created3.AddHours(3), RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair);

        await rig.Analytics.Refresh();

        var blocks = rig.Analytics.Blocks;
        var fleet = blocks[0];
        Assert.Equal("4", Value(fleet, T(MessageKey.Analytics_FleetActive)));
        Assert.Equal("1", Value(fleet, T(MessageKey.Analytics_FleetOk)));
        Assert.Equal("2", Value(fleet, T(MessageKey.Analytics_FleetAttention)));
        Assert.Equal("1", Value(fleet, T(MessageKey.Analytics_FleetInRepair)));
        var requests = blocks[1];
        Assert.Equal("3", Value(requests, T(MessageKey.Analytics_ReqOpen)));
        Assert.Equal("1", Value(requests, T(MessageKey.Analytics_ReqNew)));
        Assert.Equal("3", Value(requests, T(MessageKey.Analytics_ReqCreated)));
        Assert.Equal(new[] { new StatRow("Brakes", "3") }, blocks[2].Rows);
        Assert.Equal(new[] { "1 | P1", "2 | P2", "3 | P3" }, blocks[3].Rows.Select(r => r.Label).ToArray());
        Assert.Empty(blocks[4].Rows);
        Assert.Equal("2 \u0447", Value(blocks[5], T(MessageKey.Analytics_AvgAccept)));
        Assert.Equal("5 \u0447", Value(blocks[5], T(MessageKey.Analytics_AvgRepair)));

        var zone = TimeZoneInfo.FindSystemTimeZoneById(rig.State.Settings!.DisplayTimeZone);
        var expectedWeeks = new[] { created1, created2, created3 }
            .Select(c => TimeZoneInfo.ConvertTime(c, zone).DateTime)
            .GroupBy(d => (ISOWeek.GetYear(d), ISOWeek.GetWeekOfYear(d)))
            .OrderBy(g => g.Key.Item1).ThenBy(g => g.Key.Item2)
            .Select(g => new StatRow(Translator.T(Locale.Ru, MessageKey.Analytics_WeekLabel, ("year", g.Key.Item1), ("week", g.Key.Item2)), g.Count().ToString(CultureInfo.InvariantCulture)))
            .ToArray();
        Assert.Equal(expectedWeeks, blocks[6].Rows);
    }

    [Fact]
    public async Task S7_3_Three_requests_for_one_vehicle_and_category_show_up_as_a_repeat()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store, "Brakes");
        var car = await Seeder.Car(rig.Store, "7");
        for (var i = 1; i <= 3; i++)
        {
            await Seeder.Add(rig.Store, car, category, Now.AddDays(-i));
        }

        await rig.Analytics.Refresh();

        var repeating = rig.Analytics.Blocks.Single(b => b.Title == T(MessageKey.Analytics_BlockRepeating));
        Assert.Equal(new[] { new StatRow("7 | Brakes", "3") }, repeating.Rows);
        Assert.Equal(string.Empty, repeating.EmptyText);
    }

    [Fact]
    public async Task S7_4_The_period_line_and_the_spans_follow_the_display_zone_and_the_formatter()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store);
        var car = await Seeder.Car(rig.Store);
        var created = Now.AddDays(-4);
        var id = await Seeder.Add(rig.Store, car, category, created);
        await Seeder.Move(rig.Store, rig.UserId, id, created.AddHours(26), RequestStatus.Accepted);

        await rig.Analytics.Refresh();
        var inNovokuznetsk = rig.Analytics.PeriodText;

        var zone = TimeZoneInfo.FindSystemTimeZoneById(rig.State.Settings!.DisplayTimeZone);
        Assert.Equal(
            Translator.T(Locale.Ru, MessageKey.Analytics_PeriodLine, ("from", Format.FormatInstant(Now.AddDays(-90), zone)), ("to", Format.FormatInstant(Now, zone))),
            inNovokuznetsk);
        Assert.Equal("1 \u0434 2 \u0447", Value(rig.Analytics.Blocks.Single(b => b.Title == T(MessageKey.Analytics_BlockAverages)), T(MessageKey.Analytics_AvgAccept)));

        rig.State.Settings = rig.State.Settings with { DisplayTimeZone = "Europe/Berlin" };
        await rig.Analytics.Refresh();

        Assert.NotEqual(inNovokuznetsk, rig.Analytics.PeriodText);
        Assert.Equal(Format.FormatNumber(1234), "1234");
    }

    [Fact]
    public async Task S7_4_The_period_choice_changes_which_requests_count()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store);
        var car = await Seeder.Car(rig.Store);
        await Seeder.Add(rig.Store, car, category, Now.AddDays(-20));
        await Seeder.Add(rig.Store, car, category, Now.AddDays(-60));
        await Seeder.Add(rig.Store, car, category, Now.AddDays(-200));

        async Task<string> Created(int index)
        {
            rig.Analytics.PeriodFilter = rig.Analytics.PeriodOptions[index];
            await rig.Analytics.Refresh();
            return Value(rig.Analytics.Blocks[1], T(MessageKey.Analytics_ReqCreated));
        }

        Assert.Equal("1", await Created(0));
        Assert.Equal("2", await Created(1));
        Assert.Equal("3", await Created(2));
    }
}
