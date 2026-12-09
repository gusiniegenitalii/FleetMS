using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class StoreFlowTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static async Task<Vehicle> Car(FleetStore store, string number = "31", string plate = "A1", string make = "Make", string model = "Model") =>
        (await store.CreateVehicle(new VehicleInput(number, plate, make, model, null, null), Now)).Value!;

    private static async Task<Category> Cat(FleetStore store, string name = "Brakes") =>
        (await store.CreateCategory(name)).Value!;

    private static async Task<User> Person(FleetStore store, string login, Role role = Role.Mechanic) =>
        (await store.CreateUser(new NewUser(login, char.ToUpperInvariant(login[0]) + login[1..], role), "h", Now)).Value!;

    private static ImportedRequest Row(string key, long vehicleId, long categoryId, Instant? at = null, Urgency urgency = Urgency.Low, string description = "d") =>
        new(key, 2, vehicleId, categoryId, description, urgency, null, at ?? Now);

    private static async Task<List<long>> AllIds(FleetStore store) =>
        (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Items.Select(r => r.RequestId).ToList();

    private static Task<StoreResult<RequestDetails>> Move(
        FleetStore store, long id, long userId, RequestStatus to, Instant at, string? diagnosis = null, string? work = null, string? parts = null, string? reject = null) =>
        store.ChangeStatus(id, new StatusChangeInput(userId, to, diagnosis, work, parts, reject), at);

    private static async Task Close(FleetStore store, long id, long userId, Instant start)
    {
        await Move(store, id, userId, RequestStatus.Accepted, start);
        await Move(store, id, userId, RequestStatus.Diagnosing, start.AddMinutes(1));
        await Move(store, id, userId, RequestStatus.NeedsRepair, start.AddMinutes(2), diagnosis: "diagnosis");
        await Move(store, id, userId, RequestStatus.InRepair, start.AddMinutes(3));
        await Move(store, id, userId, RequestStatus.Checking, start.AddMinutes(4), work: "work");
        await Move(store, id, userId, RequestStatus.Closed, start.AddMinutes(5));
    }

    private static async Task<int> Count(FleetStore store, long userId, NotificationKind kind) =>
        (await store.ListNotifications(userId, 1)).Items.Count(n => n.Kind == kind);

    [Fact]
    public async Task Import_creates_requests_history_and_notifications()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var first = await Person(store, "mech1");
        var second = await Person(store, "mech2");
        var admin = await Person(store, "boss", Role.Admin);
        var off = await Person(store, "mech3");
        await store.SetUserActive(off.Id, false);
        var car = await Car(store);
        var category = await Cat(store);
        var reported = Now.AddHours(-3);

        var result = await store.InsertImported(
            new[] { Row("k1", car.Id, category.Id, reported), Row("k2", car.Id, category.Id, reported, Urgency.High) },
            Now);

        Assert.Equal(2, result.Inserted);
        Assert.Equal(0, result.Skipped);
        foreach (var mechanic in new[] { first, second })
        {
            var page = await store.ListNotifications(mechanic.Id, 1);
            Assert.Equal(2, page.Total);
            Assert.Contains(page.Items, n => n.Kind == NotificationKind.Critical);
            Assert.Contains(page.Items, n => n.Kind == NotificationKind.NewRequest);
        }

        Assert.Equal(0, (await store.ListNotifications(admin.Id, 1)).Total);
        Assert.Equal(0, (await store.ListNotifications(off.Id, 1)).Total);

        var details = (await store.GetRequest((await AllIds(store))[0]))!;
        Assert.Equal(RequestStatus.New, details.Request.Status);
        Assert.Equal(reported, details.Request.CreatedAt);
        Assert.Equal(Now, details.Request.ImportedAt);
        var change = Assert.Single(details.Changes);
        Assert.Null(change.FromStatus);
        Assert.Equal(RequestStatus.New, change.ToStatus);
        Assert.Null(change.UserId);
        Assert.Equal(reported, change.At);
        Assert.Null(details.AssignedDisplayName);
    }

    [Fact]
    public async Task Import_skips_keys_that_are_already_there()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var car = await Car(store);
        var category = await Cat(store);

        var first = await store.InsertImported(new[] { Row("a", car.Id, category.Id), Row("a", car.Id, category.Id), Row("b", car.Id, category.Id) }, Now);
        Assert.Equal(2, first.Inserted);
        Assert.Equal(1, first.Skipped);

        var second = await store.InsertImported(new[] { Row("a", car.Id, category.Id), Row("c", car.Id, category.Id) }, Now);
        Assert.Equal(1, second.Inserted);
        Assert.Equal(1, second.Skipped);
        Assert.Equal(0, (await store.InsertImported(Array.Empty<ImportedRequest>(), Now)).Inserted);
        Assert.Equal(3, (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Total);
    }

    [Fact]
    public async Task A_repeat_notification_appears_on_the_third_request_in_ninety_days()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = await Person(store, "mech");
        var admin = await Person(store, "boss", Role.Admin);
        var car = await Car(store);
        var category = await Cat(store);
        var edge = Now.AddDays(-90);

        await store.InsertImported(new[] { Row("1", car.Id, category.Id, edge), Row("2", car.Id, category.Id, Now.AddDays(-1)) }, Now);
        Assert.Equal(0, await Count(store, mechanic.Id, NotificationKind.Repeat));

        await store.InsertImported(new[] { Row("3", car.Id, category.Id, Now) }, Now);
        Assert.Equal(1, await Count(store, mechanic.Id, NotificationKind.Repeat));
        Assert.Equal(1, await Count(store, admin.Id, NotificationKind.Repeat));

        await store.InsertImported(new[] { Row("4", car.Id, category.Id, Now) }, Now);
        Assert.Equal(2, await Count(store, mechanic.Id, NotificationKind.Repeat));
    }

    [Fact]
    public async Task Requests_older_than_ninety_days_and_rejected_ones_do_not_count_for_a_repeat()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = await Person(store, "mech");
        var car = await Car(store);
        var old = await Cat(store, "Old");
        var rejected = await Cat(store, "Rejected");

        await store.InsertImported(
            new[] { Row("o1", car.Id, old.Id, Now.AddDays(-90).AddSeconds(-1)), Row("o2", car.Id, old.Id, Now.AddDays(-1)), Row("o3", car.Id, old.Id, Now) },
            Now);
        Assert.Equal(0, await Count(store, mechanic.Id, NotificationKind.Repeat));

        await store.InsertImported(new[] { Row("r1", car.Id, rejected.Id), Row("r2", car.Id, rejected.Id) }, Now);
        var firstId = (await store.ListHistory(new HistoryFilter(car.Id, rejected.Id, null, false, 1), Now)).Items[^1].RequestId;
        await Move(store, firstId, mechanic.Id, RequestStatus.Rejected, Now, reject: "not a fault");

        await store.InsertImported(new[] { Row("r3", car.Id, rejected.Id) }, Now);
        Assert.Equal(0, await Count(store, mechanic.Id, NotificationKind.Repeat));

        await store.InsertImported(new[] { Row("r4", car.Id, rejected.Id) }, Now);
        Assert.Equal(1, await Count(store, mechanic.Id, NotificationKind.Repeat));
    }

    [Fact]
    public async Task Import_runs_are_recorded_and_listed_newest_first()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var admin = await Person(store, "boss", Role.Admin);

        await store.RecordImportRun(new ImportRunInput(Now, Now.AddSeconds(5), admin.Id, 10, 7, 2, 1, null, "log one"));
        await store.RecordImportRun(new ImportRunInput(Now.AddHours(1), Now.AddHours(1).AddSeconds(2), null, 0, 0, 0, 0, ErrorCode.SheetUnavailable, null));

        var runs = await store.ListImportRuns(10);
        Assert.Equal(2, runs.Count);
        Assert.Equal(ErrorCode.SheetUnavailable, runs[0].ErrorCode);
        Assert.Null(runs[0].UserId);
        Assert.Equal(7, runs[1].Imported);
        Assert.Equal("log one", runs[1].Log);
        Assert.Equal(admin.Id, runs[1].UserId);
        Assert.Single(await store.ListImportRuns(1));
        Assert.Empty(await store.ListImportRuns(0));
    }

    [Fact]
    public async Task Request_list_filters_and_orders_open_requests_by_urgency_then_age()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var first = await Car(store, "31", "A1", "Make", "Model");
        var second = await Car(store, "9", "B2", "Volvo", "FH");
        var brakes = await Cat(store, "Brakes");
        var engine = await Cat(store, "Engine");
        await store.InsertImported(
            new[]
            {
                Row("low", first.Id, brakes.Id, Now.AddDays(-5), Urgency.Low, "squeak"),
                Row("high", second.Id, engine.Id, Now.AddDays(-1), Urgency.High, "overheating"),
                Row("medium", first.Id, engine.Id, Now.AddDays(-3), Urgency.Medium, "noise"),
            },
            Now);

        RequestFilter Filter(string? query = null, Urgency? urgency = null, long? categoryId = null, bool openOnly = true, RequestStatus[]? statuses = null, int page = 1) =>
            new(statuses, openOnly, urgency, categoryId, query, page);

        var open = await store.ListRequests(Filter());
        Assert.Equal(new[] { Urgency.High, Urgency.Medium, Urgency.Low }, open.Items.Select(r => r.Urgency));
        Assert.Equal(1, (await store.ListRequests(Filter(urgency: Urgency.Low))).Total);
        Assert.Equal(2, (await store.ListRequests(Filter(categoryId: engine.Id))).Total);
        Assert.Equal(1, (await store.ListRequests(Filter("volvo"))).Total);
        Assert.Equal(1, (await store.ListRequests(Filter("fh"))).Total);
        Assert.Equal(1, (await store.ListRequests(Filter("b2"))).Total);
        Assert.Equal(1, (await store.ListRequests(Filter(" b 2 "))).Total);
        Assert.Equal(2, (await store.ListRequests(Filter("31"))).Total);
        Assert.Equal(2, (await store.ListRequests(Filter("ENGINE"))).Total);
        Assert.Equal(1, (await store.ListRequests(Filter("overheat"))).Total);
        Assert.Equal(2, (await store.ListRequests(Filter("make"))).Total);
        Assert.Equal(3, (await store.ListRequests(Filter("   "))).Total);
        Assert.Equal(0, (await store.ListRequests(Filter("nothing like this"))).Total);

        var lowId = (await store.ListHistory(new HistoryFilter(null, brakes.Id, null, false, 1), Now)).Items[0].RequestId;
        var mediumId = (await store.ListHistory(new HistoryFilter(first.Id, engine.Id, null, false, 1), Now)).Items[0].RequestId;
        await Move(store, lowId, user.Id, RequestStatus.Rejected, Now, reject: "a");
        await Move(store, mediumId, user.Id, RequestStatus.Rejected, Now, reject: "b");

        Assert.Equal(1, (await store.ListRequests(Filter())).Total);
        Assert.Equal(3, (await store.ListRequests(Filter(openOnly: false))).Total);
        Assert.Equal(0, (await store.ListRequests(Filter(openOnly: false, statuses: new[] { RequestStatus.Closed }))).Total);
        Assert.Equal(3, (await store.ListRequests(Filter(openOnly: false, statuses: new[] { RequestStatus.New, RequestStatus.Rejected }))).Total);

        var closed = await store.ListRequests(Filter(openOnly: false, statuses: new[] { RequestStatus.Rejected }));
        Assert.Equal(2, closed.Total);
        Assert.Equal(new[] { Urgency.Medium, Urgency.Low }, closed.Items.Select(r => r.Urgency));
    }

    [Fact]
    public async Task Request_list_pages_hold_twenty_rows_and_clamp_the_page_number()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var car = await Car(store);
        var category = await Cat(store);
        var rows = Enumerable.Range(0, 45).Select(i => Row($"k{i}", car.Id, category.Id, Now.AddMinutes(-i))).ToList();
        await store.InsertImported(rows, Now);

        RequestFilter Page(int number) => new(null, true, null, null, null, number);

        var first = await store.ListRequests(Page(1));
        Assert.Equal(20, first.Items.Count);
        Assert.Equal(3, first.PageCount);
        Assert.Equal(45, first.Total);
        Assert.Equal(20, (await store.ListRequests(Page(2))).Items.Count);
        Assert.Equal(5, (await store.ListRequests(Page(3))).Items.Count);
        Assert.Equal(1, (await store.ListRequests(Page(0))).PageNumber);
        Assert.Equal(3, (await store.ListRequests(Page(99))).PageNumber);

        var empty = await Task.FromResult(await store.ListRequests(new RequestFilter(null, true, null, null, "zzz", 5)));
        Assert.Equal(1, empty.PageCount);
        Assert.Equal(1, empty.PageNumber);
        Assert.Empty(empty.Items);
    }

    [Fact]
    public async Task A_request_goes_through_the_whole_lifecycle()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var car = await Car(store);
        var category = await Cat(store);
        await store.InsertImported(new[] { Row("k", car.Id, category.Id) }, Now);
        var id = (await AllIds(store))[0];
        var start = Now.AddHours(1);

        var accepted = await Move(store, id, user.Id, RequestStatus.Accepted, start);
        Assert.Equal(StoreStatus.Ok, accepted.Status);
        Assert.Equal(user.Id, accepted.Value!.Request.AssignedUserId);
        Assert.Equal("Mech", accepted.Value.AssignedDisplayName);

        await Move(store, id, user.Id, RequestStatus.Diagnosing, start.AddMinutes(1));
        await Move(store, id, user.Id, RequestStatus.NeedsRepair, start.AddMinutes(2), diagnosis: "bad pump");
        await Move(store, id, user.Id, RequestStatus.InRepair, start.AddMinutes(3), parts: "pump");
        await Move(store, id, user.Id, RequestStatus.Checking, start.AddMinutes(4), work: "replaced");
        var closed = await Move(store, id, user.Id, RequestStatus.Closed, start.AddMinutes(5));

        var details = closed.Value!;
        Assert.Equal(RequestStatus.Closed, details.Request.Status);
        Assert.Equal(start.AddMinutes(5), details.Request.ClosedAt);
        Assert.Equal(start.AddMinutes(5), details.Request.UpdatedAt);
        Assert.Equal("bad pump", details.Request.DiagnosisText);
        Assert.Equal("replaced", details.Request.WorkDoneText);
        Assert.Equal("pump", details.Request.PartsNote);
        Assert.Equal(7, details.Changes.Count);
        Assert.Equal(RequestStatus.Closed, details.Changes[^1].ToStatus);
        Assert.Equal(RequestStatus.Checking, details.Changes[^1].FromStatus);

        var again = await Move(store, id, user.Id, RequestStatus.Closed, start.AddMinutes(9));
        Assert.Equal(StoreStatus.Ok, again.Status);
        Assert.Equal(7, again.Value!.Changes.Count);
        Assert.Equal(start.AddMinutes(5), again.Value.Request.UpdatedAt);

        var forbidden = await Move(store, id, user.Id, RequestStatus.New, start.AddMinutes(10));
        Assert.Equal(StoreStatus.Conflict, forbidden.Status);
        Assert.Equal(ErrorCode.TransitionNotAllowed, forbidden.Code);
        Assert.Equal(RequestStatus.Closed, (await store.GetRequest(id))!.Request.Status);
    }

    [Fact]
    public async Task Rejecting_a_request_keeps_the_reason()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var car = await Car(store);
        var category = await Cat(store);
        await store.InsertImported(new[] { Row("k", car.Id, category.Id) }, Now);
        var id = (await AllIds(store))[0];

        var result = await Move(store, id, user.Id, RequestStatus.Rejected, Now.AddHours(1), reject: "not a fault");

        Assert.Equal("not a fault", result.Value!.Request.RejectReason);
        Assert.Null(result.Value.Request.ClosedAt);
        Assert.Null(result.Value.AssignedDisplayName);
    }

    [Fact]
    public async Task Two_clients_accepting_one_request_at_once_leave_one_change()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await using var other = await db.OpenStore();
        var first = await Person(store, "mech1");
        var second = await Person(store, "mech2");
        var car = await Car(store);
        var category = await Cat(store);
        await store.InsertImported(new[] { Row("k", car.Id, category.Id) }, Now);
        var id = (await AllIds(store))[0];

        var results = await Task.WhenAll(
            Move(store, id, first.Id, RequestStatus.Accepted, Now.AddHours(1)),
            Move(other, id, second.Id, RequestStatus.Accepted, Now.AddHours(1)));

        Assert.All(results, r => Assert.Equal(StoreStatus.Ok, r.Status));
        var details = (await store.GetRequest(id))!;
        Assert.Equal(2, details.Changes.Count);
        Assert.Contains(details.Request.AssignedUserId, new long?[] { first.Id, second.Id });
    }

    [Fact]
    public async Task Vehicle_card_shows_state_open_requests_finished_ones_and_repeats()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var car = await Car(store);
        var category = await Cat(store);

        var empty = (await store.GetVehicleCard(car.Id, Now))!;
        Assert.Equal(VehicleState.Ok, empty.State);
        Assert.Empty(empty.Open);
        Assert.Empty(empty.LastFinished);
        Assert.Empty(empty.Repeating);

        await store.InsertImported(new[] { Row("a", car.Id, category.Id, Now.AddDays(-1), Urgency.High) }, Now);
        var id = (await AllIds(store))[0];
        Assert.Equal(VehicleState.Attention, (await store.GetVehicleCard(car.Id, Now))!.State);
        Assert.Single((await store.GetVehicleCard(car.Id, Now))!.Open);

        await Move(store, id, user.Id, RequestStatus.Accepted, Now);
        await Move(store, id, user.Id, RequestStatus.Diagnosing, Now.AddMinutes(1));
        await Move(store, id, user.Id, RequestStatus.NeedsRepair, Now.AddMinutes(2), diagnosis: "d");
        await Move(store, id, user.Id, RequestStatus.InRepair, Now.AddMinutes(3));
        Assert.Equal(VehicleState.InRepair, (await store.GetVehicleCard(car.Id, Now))!.State);

        await Move(store, id, user.Id, RequestStatus.Checking, Now.AddMinutes(4), work: "w");
        await Move(store, id, user.Id, RequestStatus.Closed, Now.AddMinutes(5));
        var done = (await store.GetVehicleCard(car.Id, Now))!;
        Assert.Equal(VehicleState.Ok, done.State);
        Assert.Empty(done.Open);
        Assert.Single(done.LastFinished);
        Assert.Equal(Now.AddMinutes(5), done.LastFinished[0].ClosedAt);

        await store.InsertImported(
            new[] { Row("b", car.Id, category.Id, Now), Row("c", car.Id, category.Id, Now), Row("d", car.Id, category.Id, Now.AddDays(-100)) },
            Now);
        var repeating = (await store.GetVehicleCard(car.Id, Now))!.Repeating;
        var info = Assert.Single(repeating);
        Assert.Equal(category.Id, info.CategoryId);
        Assert.Equal("Brakes", info.CategoryName);
        Assert.Equal(3, info.Count);
    }

    [Fact]
    public async Task Vehicle_card_lists_ten_latest_finished_requests()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var car = await Car(store);
        var category = await Cat(store);
        await store.InsertImported(Enumerable.Range(0, 11).Select(i => Row($"k{i}", car.Id, category.Id, Now.AddDays(-200 + i))).ToList(), Now);
        var ids = await AllIds(store);
        for (var i = 0; i < ids.Count; i++)
        {
            await Close(store, ids[i], user.Id, Now.AddHours(i));
        }

        var card = (await store.GetVehicleCard(car.Id, Now))!;

        Assert.Equal(10, card.LastFinished.Count);
        Assert.Equal(card.LastFinished.OrderByDescending(r => r.ClosedAt).Select(r => r.RequestId), card.LastFinished.Select(r => r.RequestId));
    }

    [Fact]
    public async Task History_filters_by_vehicle_category_period_and_finish()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var user = await Person(store, "mech");
        var first = await Car(store, "31", "A1");
        var second = await Car(store, "9", "B2");
        var brakes = await Cat(store, "Brakes");
        var engine = await Cat(store, "Engine");
        await store.InsertImported(
            new[]
            {
                Row("edge", first.Id, brakes.Id, Now.AddDays(-30)),
                Row("beyond", first.Id, engine.Id, Now.AddDays(-30).AddSeconds(-1)),
                Row("recent", second.Id, engine.Id, Now.AddDays(-1)),
            },
            Now);
        var edgeId = (await store.ListHistory(new HistoryFilter(first.Id, brakes.Id, null, false, 1), Now)).Items[0].RequestId;
        await Move(store, edgeId, user.Id, RequestStatus.Rejected, Now, reject: "r");

        Assert.Equal(3, (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Total);
        Assert.Equal(2, (await store.ListHistory(new HistoryFilter(first.Id, null, null, false, 1), Now)).Total);
        Assert.Equal(2, (await store.ListHistory(new HistoryFilter(null, engine.Id, null, false, 1), Now)).Total);
        Assert.Equal(2, (await store.ListHistory(new HistoryFilter(null, null, 30, false, 1), Now)).Total);
        Assert.Equal(1, (await store.ListHistory(new HistoryFilter(null, null, null, true, 1), Now)).Total);

        var all = (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Items;
        Assert.Equal(all.OrderByDescending(r => r.CreatedAt).Select(r => r.RequestId), all.Select(r => r.RequestId));
    }

    [Fact]
    public async Task History_pages_and_export_respect_their_limits()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var car = await Car(store);
        var category = await Cat(store);
        await store.InsertImported(Enumerable.Range(0, 25).Select(i => Row($"k{i}", car.Id, category.Id, Now.AddMinutes(-i))).ToList(), Now);
        var filter = new HistoryFilter(null, null, null, false, 2);

        var page = await store.ListHistory(filter, Now);
        Assert.Equal(5, page.Items.Count);
        Assert.Equal(2, page.PageCount);
        Assert.Equal(25, page.Total);
        Assert.Equal(25, (await store.ExportHistory(filter, Now, 100)).Count);
        Assert.Equal(2, (await store.ExportHistory(filter, Now, 2)).Count);
        Assert.Empty(await store.ExportHistory(filter, Now, 0));
    }
}
