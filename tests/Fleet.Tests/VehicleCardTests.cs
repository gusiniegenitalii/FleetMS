using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class VehicleCardTests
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
            Clock = new FakeClock(Now);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public long UserId { get; }

        public AppState State { get; }

        public FakeClock Clock { get; }

        public static async Task<Rig> Create(Role role = Role.Mechanic)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            var user = (await store.CreateUser(new NewUser("root", "Root", role), "hash", Now)).Value!;
            session.SignIn(user);
            return new Rig(db, store, session, user.Id);
        }

        public VehicleDetailsViewModel Card(Vehicle vehicle) => new(Session, State, Store, Clock, vehicle);

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    [Fact]
    public async Task S5_3_The_card_shows_the_details_the_state_the_faults_the_finished_requests_and_the_repeats()
    {
        await using var rig = await Rig.Create();
        var car = (await rig.Store.CreateVehicle(new VehicleInput("31", "A412BK142", "Kamaz", "5320", 1200, new DateOnly(2026, 7, 1)), Now)).Value!;
        var brakes = await Seeder.Cat(rig.Store, "Brakes");
        var engine = await Seeder.Cat(rig.Store, "Engine");
        var closedA = await Seeder.Add(rig.Store, car, brakes, Now.AddDays(-20), "<b>Leak</b> & {0}");
        var closedB = await Seeder.Add(rig.Store, car, brakes, Now.AddDays(-15));
        var open = await Seeder.Add(rig.Store, car, brakes, Now.AddDays(-2), urgency: Urgency.High);
        var other = await Seeder.Add(rig.Store, car, engine, Now.AddDays(-1));
        await Seeder.Close(rig.Store, rig.UserId, closedA, Now.AddDays(-18));
        await Seeder.Close(rig.Store, rig.UserId, closedB, Now.AddDays(-14));
        var card = rig.Card(car);

        var result = await card.Load();

        Assert.True(result.Ok);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.Card_Title, ("fleetNumber", "31")), card.Title);
        Assert.Equal(
            new[] { "31", "A412BK142", "Kamaz", "5320", "1200", "2026-07-01" },
            card.Info.Select(i => i.Value).ToArray());
        Assert.Equal(T(MessageKey.Field_FleetNumber), card.Info[0].Label);
        Assert.Equal("\u25CF " + T(MessageKey.State_Attention), card.StateText);
        Assert.Equal(2, card.Faults.Count);
        Assert.Equal(
            Translator.T(Locale.Ru, MessageKey.Card_FaultLine, ("id", open), ("category", "Brakes"), ("urgency", T(MessageKey.Urgency_High)), ("status", T(MessageKey.Status_New))),
            card.Faults[0]);
        Assert.Contains("Engine", card.Faults[1], StringComparison.Ordinal);
        Assert.Contains(other.ToString(System.Globalization.CultureInfo.InvariantCulture), card.Faults[1], StringComparison.Ordinal);
        Assert.Equal(2, card.Finished.Count);
        Assert.Equal("<b>Leak</b> & {0}", card.Finished[1].Description);
        Assert.All(card.Finished, f => Assert.Equal(("diagnosis", "work"), (f.Diagnosis, f.Work)));
        Assert.Equal(
            Translator.T(Locale.Ru, MessageKey.Card_RepeatLine, ("category", "Brakes"), ("count", 3)),
            Assert.Single(card.Repeats));
        Assert.Equal(string.Empty, card.FaultsEmptyText);
        Assert.Equal(string.Empty, card.FinishedEmptyText);
        Assert.Equal(string.Empty, card.RepeatsEmptyText);
    }

    [Fact]
    public async Task S5_3_The_state_is_a_word_with_a_shape_for_each_of_the_three_states()
    {
        await using var rig = await Rig.Create();
        var category = await Seeder.Cat(rig.Store);
        var fine = await Seeder.Car(rig.Store, "1");
        var attention = await Seeder.Car(rig.Store, "2");
        var repair = await Seeder.Car(rig.Store, "3");
        await Seeder.Add(rig.Store, attention, category, Now.AddDays(-1));
        var inRepair = await Seeder.Add(rig.Store, repair, category, Now.AddDays(-1));
        await Seeder.Move(rig.Store, rig.UserId, inRepair, Now, RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair);
        var texts = new List<string>();

        foreach (var car in new[] { fine, attention, repair })
        {
            var card = rig.Card(car);
            await card.Load();
            texts.Add(card.StateText);
        }

        Assert.Equal(
            new[] { "\u2713 " + T(MessageKey.State_Ok), "\u25CF " + T(MessageKey.State_Attention), "\u25B2 " + T(MessageKey.State_InRepair) },
            texts);
    }

    [Fact]
    public async Task S5_3_Only_the_ten_latest_finished_requests_show_newest_first_and_empty_lists_say_so()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var category = await Seeder.Cat(rig.Store);
        var empty = rig.Card(car);
        await empty.Load();
        Assert.Equal(T(MessageKey.Card_NoFaults), empty.FaultsEmptyText);
        Assert.Equal(T(MessageKey.Card_NoFinished), empty.FinishedEmptyText);
        Assert.Equal(T(MessageKey.Card_NoRepeats), empty.RepeatsEmptyText);
        Assert.Equal("\u2014", empty.Info[4].Value);
        Assert.Equal("\u2014", empty.Info[5].Value);

        for (var i = 0; i < 12; i++)
        {
            var id = await Seeder.Add(rig.Store, car, category, Now.AddDays(-60 + i), "finished " + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
            await Seeder.Close(rig.Store, rig.UserId, id, Now.AddDays(-50 + i));
        }

        var card = rig.Card(car);
        await card.Load();

        Assert.Equal(10, card.Finished.Count);
        Assert.Equal("finished 11", card.Finished[0].Description);
        Assert.Equal("finished 02", card.Finished[9].Description);
    }

    [Fact]
    public async Task S5_4_The_card_of_an_inactive_vehicle_opens_with_a_note()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var active = rig.Card(car);
        await active.Load();
        Assert.False(active.IsInactive);
        Assert.Equal(string.Empty, active.InactiveNote);

        await rig.Store.SetVehicleActive(car.Id, false);
        var card = rig.Card(car);
        var result = await card.Load();

        Assert.True(result.Ok);
        Assert.True(card.IsInactive);
        Assert.Equal(T(MessageKey.Card_InactiveNote), card.InactiveNote);
        Assert.Equal("31", card.Info[0].Value);
    }

    [Theory]
    [InlineData(Role.Mechanic)]
    [InlineData(Role.Admin)]
    public async Task S5_9_Mechanic_and_admin_open_the_card_with_the_edit_button(Role role)
    {
        await using var rig = await Rig.Create(role);
        var card = rig.Card(await Seeder.Car(rig.Store));

        var result = await card.Load();

        Assert.True(result.Ok);
        Assert.True(card.CanEdit);
    }

    [Fact]
    public async Task S5_9_Nobody_signed_in_cannot_open_the_card_and_a_missing_vehicle_shows_nothing()
    {
        await using var rig = await Rig.Create();
        var car = await Seeder.Car(rig.Store);
        var signedOut = new VehicleDetailsViewModel(new Session(), rig.State, rig.Store, rig.Clock, car);

        Assert.False((await signedOut.Load()).Ok);
        Assert.False(signedOut.CanEdit);
        Assert.Empty(signedOut.Info);

        var ghost = new VehicleDetailsViewModel(rig.Session, rig.State, rig.Store, rig.Clock, car with { Id = 999_999 });
        Assert.False((await ghost.Load()).Ok);
        Assert.Empty(ghost.Info);
    }
}
