using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.Jobs;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class NotificationsTests
{
    private static readonly Instant T0 = new(2026, 8, 2, 6, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;

        private Rig(StoreFixture db, FleetStore store)
        {
            _db = db;
            Store = store;
        }

        public FleetStore Store { get; }

        public StoreFixture Db => _db;

        public long MechA { get; private set; }

        public long MechB { get; private set; }

        public long Admin { get; private set; }

        public long Inactive { get; private set; }

        public static async Task<Rig> Create()
        {
            var db = await StoreFixture.Create();
            var rig = new Rig(db, await db.OpenStore());
            rig.MechA = await Seeder.User(rig.Store, Role.Mechanic, "mecha");
            rig.MechB = await Seeder.User(rig.Store, Role.Mechanic, "mechb");
            rig.Admin = await Seeder.User(rig.Store, Role.Admin, "boss");
            rig.Inactive = await Seeder.User(rig.Store, Role.Mechanic, "gone");
            await rig.Store.SetUserActive(rig.Inactive, false);
            return rig;
        }

        public async Task<IReadOnlyList<Notification>> Of(long userId)
        {
            var all = new List<Notification>();
            var number = 1;
            Page<Notification> page;
            do
            {
                page = await Store.ListNotifications(userId, number++);
                all.AddRange(page.Items);
            }
            while (number <= page.PageCount);
            return all;
        }

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static Session SignedIn(User user)
    {
        var session = new Session();
        session.SignIn(user);
        return session;
    }

    private static (Session Session, AppState State, ShellViewModel Shell, FakeClock Clock) Context(Rig rig, long userId, Role role)
    {
        var session = SignedIn(new User(userId, "u" + userId, "User", role, true, DateTimeOffset.UnixEpoch));
        var state = new AppState { Settings = Builders.ValidSettings(), Store = rig.Store };
        return (session, state, new ShellViewModel(session, new FakeNavigator(), new FakeAudit()), new FakeClock(T0.AddDays(10)));
    }

    [Fact]
    public async Task S6_1_Every_active_mechanic_gets_one_notification_for_a_new_request_and_nobody_else_does()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);

        var normal = await Seeder.Add(rig.Store, car, category, T0);
        var urgent = await Seeder.Add(rig.Store, car, category, T0.AddHours(1), urgency: Urgency.High);

        foreach (var mechanic in new[] { rig.MechA, rig.MechB })
        {
            var got = await rig.Of(mechanic);
            Assert.Equal(2, got.Count);
            Assert.Equal(NotificationKind.NewRequest, Assert.Single(got, n => n.RequestId == normal).Kind);
            Assert.Equal(NotificationKind.Critical, Assert.Single(got, n => n.RequestId == urgent).Kind);
        }

        Assert.Empty(await rig.Of(rig.Admin));
        Assert.Empty(await rig.Of(rig.Inactive));
    }

    [Fact]
    public async Task S6_2_The_third_request_for_a_vehicle_and_category_sends_a_repeat_to_mechanics_and_admin()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Add(rig.Store, car, category, T0.AddDays(1));

        foreach (var user in new[] { rig.MechA, rig.MechB, rig.Admin })
        {
            Assert.DoesNotContain(await rig.Of(user), n => n.Kind == NotificationKind.Repeat);
        }

        var third = await Seeder.Add(rig.Store, car, category, T0.AddDays(2));

        foreach (var user in new[] { rig.MechA, rig.MechB, rig.Admin })
        {
            var repeat = Assert.Single(await rig.Of(user), n => n.Kind == NotificationKind.Repeat);
            Assert.Equal(third, repeat.RequestId);
        }

        Assert.DoesNotContain(await rig.Of(rig.Inactive), n => n.Kind == NotificationKind.Repeat);
    }

    [Fact]
    public async Task S6_2_Loading_the_same_rows_again_creates_no_second_notification()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        var rows = Enumerable.Range(0, 3)
            .Select(i => new ImportedRequest("same" + i, 2 + i, car.Id, category.Id, "row" + i, Urgency.Medium, null, T0.AddDays(i)))
            .ToList();
        await rig.Store.InsertImported(rows, T0);
        var before = (await rig.Of(rig.MechA)).Count;

        var again = await rig.Store.InsertImported(rows, T0.AddHours(1));

        Assert.Equal(new InsertResult(0, 3), again);
        Assert.Equal(before, (await rig.Of(rig.MechA)).Count);
        Assert.Equal(1, (await rig.Of(rig.Admin)).Count(n => n.Kind == NotificationKind.Repeat));
    }

    [Fact]
    public async Task S6_3_A_new_request_waiting_exactly_the_stale_hours_is_reported_once_to_mechanics_and_admin()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        var waiting = await Seeder.Add(rig.Store, car, category, T0);
        var taken = await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Move(rig.Store, rig.MechA, taken, T0.AddMinutes(5), RequestStatus.Accepted);

        Assert.Equal(0, await rig.Store.ScanStale(T0.AddHours(4).AddSeconds(-1), 4));
        Assert.Equal(3, await rig.Store.ScanStale(T0.AddHours(4), 4));

        foreach (var user in new[] { rig.MechA, rig.MechB, rig.Admin })
        {
            var stale = Assert.Single(await rig.Of(user), n => n.Kind == NotificationKind.Stale);
            Assert.Equal(waiting, stale.RequestId);
        }

        Assert.DoesNotContain(await rig.Of(rig.Inactive), n => n.Kind == NotificationKind.Stale);
        Assert.Equal(0, await rig.Store.ScanStale(T0.AddHours(9), 4));
    }

    [Fact]
    public async Task S6_3_Two_clients_scanning_at_once_create_each_notification_once()
    {
        await using var rig = await Rig.Create();
        await using var second = await rig.Db.OpenStore();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);

        var created = await Task.WhenAll(rig.Store.ScanStale(T0.AddHours(5), 4), second.ScanStale(T0.AddHours(5), 4));

        Assert.Equal(3, created.Sum());
        foreach (var user in new[] { rig.MechA, rig.MechB, rig.Admin })
        {
            Assert.Single(await rig.Of(user), n => n.Kind == NotificationKind.Stale);
        }
    }

    [Fact]
    public async Task S6_5_The_user_sees_only_their_own_notifications_newest_first()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store);
        var first = await Seeder.Add(rig.Store, await Seeder.Car(rig.Store, "1"), category, T0);
        var second = await Seeder.Add(rig.Store, await Seeder.Car(rig.Store, "2"), category, T0.AddHours(2));
        var third = await Seeder.Add(rig.Store, await Seeder.Car(rig.Store, "3"), category, T0.AddHours(1));
        var (session, state, shell, clock) = Context(rig, rig.MechA, Role.Mechanic);
        var model = new NotificationsViewModel(session, state, rig.Store, clock, shell);

        var result = await model.Refresh();

        Assert.True(result.Ok);
        Assert.Equal(new[] { second, third, first }, model.Items.Select(i => i.RequestId).ToArray());
        Assert.Equal(string.Empty, model.EmptyText);
    }

    [Fact]
    public async Task S6_5_An_empty_list_has_a_text_and_a_page_holds_20()
    {
        await using var rig = await Rig.Create();
        var (adminSession, state, shell, clock) = Context(rig, rig.Admin, Role.Admin);
        var empty = new NotificationsViewModel(adminSession, state, rig.Store, clock, shell);
        await empty.Refresh();
        Assert.Empty(empty.Items);
        Assert.Equal(T(MessageKey.Notifications_Empty), empty.EmptyText);

        var category = await Seeder.Cat(rig.Store);
        var rows = new List<ImportedRequest>();
        for (var i = 0; i < 45; i++)
        {
            var car = await Seeder.Car(rig.Store, "v" + i);
            rows.Add(new ImportedRequest("k" + i, 2 + i, car.Id, category.Id, "row" + i, Urgency.Medium, null, T0.AddMinutes(i)));
        }

        await rig.Store.InsertImported(rows, T0);
        var (session, _, mechShell, _) = Context(rig, rig.MechA, Role.Mechanic);
        var model = new NotificationsViewModel(session, state, rig.Store, clock, mechShell);

        await model.Refresh();
        Assert.Equal(20, model.Items.Count);
        Assert.Equal((1, 3), (model.PageNumber, model.PageCount));
        Assert.False(model.PreviousCommand.CanExecute(null));
        await model.NextCommand.ExecuteAsync(null);
        Assert.Equal(2, model.PageNumber);
        await model.PreviousCommand.ExecuteAsync(null);
        Assert.Equal(1, model.PageNumber);
        Assert.True((await model.NextPage()).Ok);
        Assert.True((await model.NextPage()).Ok);
        Assert.Equal(5, model.Items.Count);
        Assert.False(model.NextCommand.CanExecute(null));
        Assert.False((await model.NextPage()).Ok);
        Assert.True((await model.PreviousPage()).Ok);
        Assert.False((await new NotificationsViewModel(new Session(), state, rig.Store, clock, shell).Refresh()).Ok);
    }

    [Fact]
    public async Task S6_6_The_menu_shows_the_unread_number_while_it_is_above_zero_and_the_poll_and_marking_update_it()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Add(rig.Store, car, category, T0.AddHours(1));
        var (session, state, shell, clock) = Context(rig, rig.MechA, Role.Mechanic);
        var time = new ManualTimeProvider();
        var poller = new NotificationPoller(rig.Store, session, shell, time);
        string Title() => shell.Menu.Single(m => m.Section == MenuSection.Notifications).Title;
        Assert.Equal(T(MessageKey.Menu_Notifications), Title());

        poller.Start();
        time.Fire();
        Assert.True(await WaitFor(() => shell.UnreadCount == 2));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Menu_NotificationsUnread, ("count", 2)), Title());

        var model = new NotificationsViewModel(session, state, rig.Store, clock, shell);
        await model.Refresh();
        await model.MarkRead(model.Items[0]);
        Assert.Equal(1, shell.UnreadCount);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Menu_NotificationsUnread, ("count", 1)), Title());

        await model.MarkAllRead();
        Assert.Equal(0, shell.UnreadCount);
        Assert.Equal(T(MessageKey.Menu_Notifications), Title());
        poller.Dispose();
    }

    [Fact]
    public async Task S6_7_Marking_an_own_notification_read_sets_the_time_once_and_a_foreign_or_missing_one_is_not_found()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        var own = (await rig.Of(rig.MechA)).Single();
        var foreign = (await rig.Of(rig.MechB)).Single();

        var first = await rig.Store.MarkRead(rig.MechA, own.Id, T0.AddHours(1));
        var again = await rig.Store.MarkRead(rig.MechA, own.Id, T0.AddHours(2));

        Assert.Equal(StoreStatus.Ok, first.Status);
        Assert.Equal(T0.AddHours(1), first.Value!.ReadAt);
        Assert.Equal(StoreStatus.Ok, again.Status);
        Assert.Equal(T0.AddHours(1), again.Value!.ReadAt);

        var wrongUser = await rig.Store.MarkRead(rig.MechA, foreign.Id, T0.AddHours(3));
        var missing = await rig.Store.MarkRead(rig.MechA, 999_999, T0.AddHours(3));

        Assert.Equal(StoreStatus.NotFound, wrongUser.Status);
        Assert.Equal(StoreStatus.NotFound, missing.Status);
        Assert.Null((await rig.Of(rig.MechB)).Single().ReadAt);
    }

    [Fact]
    public async Task S6_7_Marking_all_read_touches_only_the_users_own_notifications()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Add(rig.Store, car, category, T0.AddHours(1));

        await rig.Store.MarkAllRead(rig.MechA, T0.AddHours(5));

        Assert.All(await rig.Of(rig.MechA), n => Assert.Equal(T0.AddHours(5), n.ReadAt));
        Assert.All(await rig.Of(rig.MechB), n => Assert.Null(n.ReadAt));
        Assert.Equal(0, await rig.Store.CountUnread(rig.MechA));
        Assert.Equal(2, await rig.Store.CountUnread(rig.MechB));
    }

    [Fact]
    public async Task S6_7_The_window_model_ignores_a_notification_that_is_not_the_users()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        var foreign = (await rig.Of(rig.MechB)).Single();
        var (session, state, shell, clock) = Context(rig, rig.MechA, Role.Mechanic);
        var model = new NotificationsViewModel(session, state, rig.Store, clock, shell);
        await model.Refresh();

        var result = await model.MarkRead(new NotificationItem(foreign.Id, foreign.RequestId, "x", "x", true, "x"));

        Assert.False(result.Ok);
        Assert.False((await model.MarkRead(null)).Ok);
        Assert.Null((await rig.Of(rig.MechB)).Single().ReadAt);
        Assert.True(model.Items.Single().IsUnread);
    }

    [Fact]
    public async Task S6_8_Each_kind_has_its_own_text_from_the_dictionary_with_the_request_vehicle_and_category()
    {
        foreach (var key in new[] { MessageKey.Notif_NewRequest, MessageKey.Notif_Critical, MessageKey.Notif_Stale, MessageKey.Notif_Repeat })
        {
            var template = T(key);
            Assert.Contains("{id}", template, StringComparison.Ordinal);
            Assert.Contains("{vehicle}", template, StringComparison.Ordinal);
            Assert.Contains("{category}", template, StringComparison.Ordinal);
        }

        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store, "T-17");
        var category = await Seeder.Cat(rig.Store, "Suspension");
        await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Add(rig.Store, car, category, T0.AddDays(1), urgency: Urgency.High);
        await Seeder.Add(rig.Store, car, category, T0.AddDays(2));
        await rig.Store.ScanStale(T0.AddDays(9), 4);
        var (session, state, shell, clock) = Context(rig, rig.MechA, Role.Mechanic);
        var model = new NotificationsViewModel(session, state, rig.Store, clock, shell);

        await model.Refresh();

        Assert.Equal(model.Items.Count, model.Items.Select(i => i.Text).Distinct().Count());
        Assert.All(model.Items, i => Assert.Contains("T-17 | PT-17", i.Text, StringComparison.Ordinal));
        Assert.All(model.Items, i => Assert.Contains("Suspension", i.Text, StringComparison.Ordinal));
        Assert.All(model.Items, i => Assert.DoesNotContain('{', i.Text));
        var kinds = new[] { "\u041D\u043E\u0432\u0430\u044F", "\u0421\u0440\u043E\u0447\u043D\u0430\u044F", "\u0434\u043E\u043B\u0433\u043E", "\u041F\u043E\u0432\u0442\u043E\u0440\u043D\u0430\u044F" };
        foreach (var word in kinds)
        {
            Assert.Contains(model.Items, i => i.Text.Contains(word, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task S6_10_An_unread_notification_says_so_in_words_and_a_read_one_does_not()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        await Seeder.Add(rig.Store, car, category, T0);
        await Seeder.Add(rig.Store, car, category, T0.AddHours(1));
        var (session, state, shell, clock) = Context(rig, rig.MechA, Role.Mechanic);
        var model = new NotificationsViewModel(session, state, rig.Store, clock, shell);
        await model.Refresh();
        Assert.All(model.Items, i => Assert.Equal((true, T(MessageKey.Notifications_New)), (i.IsUnread, i.StateText)));

        await model.MarkRead(model.Items[0]);

        Assert.Equal(string.Empty, model.Items.Single(i => !i.IsUnread).StateText);
        Assert.Equal(T(MessageKey.Notifications_New), model.Items.Single(i => i.IsUnread).StateText);
    }

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    private static async Task<bool> WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 250; i++)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(20);
        }

        return false;
    }
}
