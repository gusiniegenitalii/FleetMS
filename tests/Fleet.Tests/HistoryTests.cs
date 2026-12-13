using System.Globalization;
using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class HistoryTests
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
            History = new HistoryViewModel(session, State, store, new FakeClock(Now), Saver);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public long UserId { get; }

        public AppState State { get; }

        public FakeFileSaver Saver { get; }

        public HistoryViewModel History { get; }

        public static async Task<Rig> Create(Role role = Role.Mechanic)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            var user = (await store.CreateUser(new NewUser("root", "Root", role), "hash", Now)).Value!;
            session.SignIn(user);
            return new Rig(db, store, session, user.Id);
        }

        // A closed request created and closed at the given times.
        public async Task<long> Finished(Vehicle car, Category category, Instant created, Instant closed, string? description = null)
        {
            var id = await Seeder.Add(Store, car, category, created, description);
            await Seeder.Close(Store, UserId, id, closed);
            return id;
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    [Fact]
    public async Task S5_5_The_defaults_are_90_days_and_finished_and_the_lists_are_fixed()
    {
        await using var rig = await Rig.Create();

        Assert.Equal(90, rig.History.PeriodFilter.Days);
        Assert.True(rig.History.ScopeFilter.FinishedOnly);
        Assert.Equal(new int?[] { 30, 90, 365, null }, rig.History.PeriodOptions.Select(o => o.Days).ToArray());
        Assert.Equal(new[] { true, false }, rig.History.ScopeOptions.Select(o => o.FinishedOnly).ToArray());
        Assert.Equal(new[] { T(MessageKey.History_Period30), T(MessageKey.History_Period90), T(MessageKey.History_Period365), T(MessageKey.History_PeriodAll) }, rig.History.PeriodOptions.Select(o => o.Title).ToArray());
    }

    [Fact]
    public async Task S5_5_The_vehicle_and_category_filters_narrow_the_table()
    {
        await using var rig = await Rig.Create();
        var first = await Seeder.Car(rig.Store, "1");
        var second = await Seeder.Car(rig.Store, "2");
        var brakes = await Seeder.Cat(rig.Store, "Brakes");
        var engine = await Seeder.Cat(rig.Store, "Engine");
        await rig.Finished(first, brakes, Now.AddDays(-5), Now.AddDays(-4), "a");
        await rig.Finished(first, engine, Now.AddDays(-6), Now.AddDays(-5), "b");
        await rig.Finished(second, brakes, Now.AddDays(-7), Now.AddDays(-6), "c");
        await rig.History.Refresh();
        Assert.Equal(3, rig.History.Items.Count);

        rig.History.VehicleFilter = rig.History.VehicleOptions.Single(o => o.Id == first.Id);
        await rig.History.Refresh();
        Assert.Equal(new[] { "a", "b" }, rig.History.Items.Select(i => i.Preview).ToArray());

        rig.History.CategoryFilter = rig.History.CategoryOptions.Single(o => o.Id == engine.Id);
        await rig.History.Refresh();
        Assert.Equal(new[] { "b" }, rig.History.Items.Select(i => i.Preview).ToArray());

        rig.History.VehicleFilter = null!;
        rig.History.CategoryFilter = null!;
        Assert.Equal(first.Id, rig.History.VehicleFilter.Id);
    }

    [Fact]
    public async Task S5_5_The_period_and_the_scope_choose_the_rows()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await rig.Finished(car, category, Now.AddDays(-10), Now.AddDays(-9), "ten days");
        await rig.Finished(car, category, Now.AddDays(-60), Now.AddDays(-59), "sixty days");
        await rig.Finished(car, category, Now.AddDays(-200), Now.AddDays(-199), "two hundred days");
        await rig.Finished(car, category, Now.AddDays(-400), Now.AddDays(-399), "four hundred days");
        await Seeder.Add(rig.Store, car, category, Now.AddDays(-3), "still open");
        var rejected = await Seeder.Add(rig.Store, car, category, Now.AddDays(-2), "rejected one");
        await Seeder.Move(rig.Store, rig.UserId, rejected, Now.AddDays(-1), RequestStatus.Rejected);

        async Task<string[]> Previews()
        {
            await rig.History.Refresh();
            return rig.History.Items.Select(i => i.Preview).ToArray();
        }

        Assert.Equal(new[] { "rejected one", "ten days", "sixty days" }, await Previews());

        rig.History.PeriodFilter = rig.History.PeriodOptions[0];
        Assert.Equal(new[] { "rejected one", "ten days" }, await Previews());

        rig.History.PeriodFilter = rig.History.PeriodOptions[2];
        Assert.Equal(new[] { "rejected one", "ten days", "sixty days", "two hundred days" }, await Previews());

        rig.History.PeriodFilter = rig.History.PeriodOptions[3];
        Assert.Equal(5, (await Previews()).Length);

        rig.History.PeriodFilter = rig.History.PeriodOptions[1];
        rig.History.ScopeFilter = rig.History.ScopeOptions[1];
        Assert.Equal(new[] { "rejected one", "still open", "ten days", "sixty days" }, await Previews());
    }

    [Fact]
    public async Task S5_6_Rows_go_newest_first_then_by_number_and_a_page_holds_20()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        var sameA = await rig.Finished(car, category, Now.AddDays(-5), Now.AddDays(-4), "same a");
        var sameB = await rig.Finished(car, category, Now.AddDays(-5), Now.AddDays(-4), "same b");
        var newer = await rig.Finished(car, category, Now.AddDays(-2), Now.AddDays(-1), "newer");
        await rig.History.Refresh();

        Assert.Equal(new[] { "newer", "same b", "same a" }, rig.History.Items.Select(i => i.Preview).ToArray());
        Assert.True(newer > sameB && sameB > sameA);

        for (var i = 0; i < 22; i++)
        {
            await rig.Finished(car, category, Now.AddDays(-30).AddMinutes(i), Now.AddDays(-29), "bulk " + i.ToString("D2", CultureInfo.InvariantCulture));
        }

        await rig.History.Refresh();
        Assert.Equal(20, rig.History.Items.Count);
        Assert.Equal((1, 2), (rig.History.PageNumber, rig.History.PageCount));
        Assert.False(rig.History.PreviousCommand.CanExecute(null));
        Assert.False((await rig.History.PreviousPage()).Ok);

        Assert.True((await rig.History.NextPage()).Ok);

        Assert.Equal(5, rig.History.Items.Count);
        Assert.Equal(2, rig.History.PageNumber);
        Assert.False(rig.History.NextCommand.CanExecute(null));
        Assert.False((await rig.History.NextPage()).Ok);
        Assert.True((await rig.History.PreviousPage()).Ok);
        Assert.Equal(1, rig.History.PageNumber);
    }

    [Fact]
    public async Task S5_6_An_empty_history_and_an_empty_filter_result_have_different_texts_and_a_filter_goes_to_page_one()
    {
        await using var rig = await Rig.Create();
        await rig.History.Refresh();
        var nothing = rig.History.EmptyText;

        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        for (var i = 0; i < 25; i++)
        {
            await rig.Finished(car, category, Now.AddDays(-10).AddMinutes(i), Now.AddDays(-9));
        }

        await rig.History.Refresh();
        await rig.History.NextPage();
        Assert.Equal(2, rig.History.PageNumber);
        rig.History.PeriodFilter = rig.History.PeriodOptions[0];
        Assert.Equal(1, rig.History.PageNumber);

        rig.History.PeriodFilter = rig.History.PeriodOptions[1];
        rig.History.ScopeFilter = rig.History.ScopeOptions[1];
        rig.History.CategoryFilter = new CategoryOption("none", 999_999);
        await rig.History.Refresh();

        Assert.Equal(T(MessageKey.History_EmptyList), nothing);
        Assert.Equal(T(MessageKey.History_EmptyFilter), rig.History.EmptyText);
        Assert.NotEqual(nothing, rig.History.EmptyText);
    }

    [Theory]
    [InlineData(30, "< 1 \u0447")]
    [InlineData(5 * 60, "5 \u0447")]
    [InlineData(24 * 60, "1 \u0434")]
    [InlineData((2 * 24 * 60) + (7 * 60), "2 \u0434 7 \u0447")]
    public async Task S5_7_The_repair_time_is_whole_days_and_hours_and_a_rejected_request_has_a_dash(int minutes, string expected)
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        var created = Now.AddDays(-20);
        await rig.Finished(car, category, created, created.AddMinutes(minutes));
        var rejected = await Seeder.Add(rig.Store, car, category, created.AddHours(1));
        await Seeder.Move(rig.Store, rig.UserId, rejected, created.AddHours(3), RequestStatus.Rejected);

        await rig.History.Refresh();

        Assert.Equal(new[] { "\u2014", expected }, rig.History.Items.Select(i => i.DurationText).ToArray());
    }

    [Fact]
    public async Task S5_7_The_description_is_cut_to_a_preview_of_80_characters_on_one_line()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await rig.Finished(car, category, Now.AddDays(-5), Now.AddDays(-4), new string('a', 200) + "\nsecond line");

        await rig.History.Refresh();

        var preview = Assert.Single(rig.History.Items).Preview;
        Assert.True(preview.Length <= 80);
        Assert.DoesNotContain('\n', preview);
    }

    [Fact]
    public async Task S5_8_The_repeating_pairs_under_the_table_follow_the_rule_for_the_chosen_filter()
    {
        await using var rig = await Rig.Create();
        var first = await Seeder.Car(rig.Store, "1");
        var second = await Seeder.Car(rig.Store, "2");
        var brakes = await Seeder.Cat(rig.Store, "Brakes");
        var engine = await Seeder.Cat(rig.Store, "Engine");
        for (var i = 0; i < 3; i++)
        {
            await rig.Finished(first, brakes, Now.AddDays(-10 - i), Now.AddDays(-9 - i));
        }

        await rig.Finished(first, engine, Now.AddDays(-12), Now.AddDays(-11));
        await rig.Finished(first, engine, Now.AddDays(-13), Now.AddDays(-12));
        for (var i = 0; i < 3; i++)
        {
            await rig.Finished(second, brakes, Now.AddDays(-20 - i), Now.AddDays(-19 - i));
        }

        var dropped = await Seeder.Add(rig.Store, second, brakes, Now.AddDays(-30));
        await Seeder.Move(rig.Store, rig.UserId, dropped, Now.AddDays(-29), RequestStatus.Rejected);

        await rig.History.Refresh();

        Assert.Equal(
            new[]
            {
                Translator.T(Locale.Ru, MessageKey.History_RepeatLine, ("vehicle", "1 | P1"), ("category", "Brakes"), ("count", 3)),
                Translator.T(Locale.Ru, MessageKey.History_RepeatLine, ("vehicle", "2 | P2"), ("category", "Brakes"), ("count", 3)),
            },
            rig.History.Repeats.ToArray());
        Assert.Equal(string.Empty, rig.History.RepeatsEmptyText);

        rig.History.VehicleFilter = rig.History.VehicleOptions.Single(o => o.Id == first.Id);
        rig.History.CategoryFilter = rig.History.CategoryOptions.Single(o => o.Id == engine.Id);
        await rig.History.Refresh();

        Assert.Empty(rig.History.Repeats);
        Assert.Equal(T(MessageKey.History_NoRepeats), rig.History.RepeatsEmptyText);
    }

    [Fact]
    public async Task S5_8_The_pair_on_the_boundary_of_90_days_is_counted_and_one_second_more_is_not()
    {
        await using var rig = await Rig.Create();
        var included = await Seeder.Car(rig.Store, "1");
        var excluded = await Seeder.Car(rig.Store, "2");
        var category = await Seeder.Cat(rig.Store);
        foreach (var car in new[] { included, excluded })
        {
            await rig.Finished(car, category, Now.AddDays(-3), Now.AddDays(-2));
            await rig.Finished(car, category, Now.AddDays(-4), Now.AddDays(-3));
        }

        await rig.Finished(included, category, Now.AddDays(-90), Now.AddDays(-89));
        await rig.Finished(excluded, category, Now.AddDays(-90).AddSeconds(-1), Now.AddDays(-89));
        rig.History.PeriodFilter = rig.History.PeriodOptions[3];

        await rig.History.Refresh();

        var line = Assert.Single(rig.History.Repeats);
        Assert.Contains("1 | P1", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Role.Mechanic)]
    [InlineData(Role.Admin)]
    public async Task S5_9_Mechanic_and_admin_open_the_history(Role role)
    {
        await using var rig = await Rig.Create(role);

        Assert.True((await rig.History.Refresh()).Ok);
    }

    [Fact]
    public async Task S5_9_Nobody_signed_in_gets_no_history_and_a_reload_during_a_command_is_served_after_it()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        await rig.Finished(car, await Seeder.Cat(rig.Store), Now.AddDays(-5), Now.AddDays(-4));
        var signedOut = new HistoryViewModel(new Session(), rig.State, rig.Store, new FakeClock(Now), rig.Saver);
        Assert.False((await signedOut.Refresh()).Ok);
        Assert.Empty(signedOut.Items);

        var first = rig.History.Refresh();
        var second = rig.History.Refresh();
        await first;
        await second;

        Assert.Single(rig.History.Items);
    }
}
