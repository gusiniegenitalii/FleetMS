using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class StoreTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static VehicleInput Vehicle(string number = "31", string plate = "A1") =>
        new(number, plate, "Make", "Model", null, null);

    [Fact]
    public async Task S0A_5_Missing_entities_give_null_or_not_found_without_exceptions()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();

        Assert.Null(await store.GetUser(999));
        Assert.Null(await store.FindCredentials("nobody"));
        Assert.Null(await store.GetVehicle(999));
        Assert.Null(await store.GetCategory(999));
        Assert.Null(await store.GetRequest(999));
        Assert.Null(await store.GetVehicleCard(999, Now));
        Assert.Equal(StoreStatus.NotFound, (await store.UpdateUser(999, "x", Role.Admin)).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.SetUserActive(999, false)).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.SetPasswordHash(999, "h")).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.UpdateVehicle(999, Vehicle())).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.UpdateVehicleUsage(999, 1, null)).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.SetVehicleActive(999, false)).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.RenameCategory(999, "x")).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.SetCategoryActive(999, false)).Status);
        Assert.Equal(StoreStatus.NotFound, (await store.MarkRead(1, 999, Now)).Status);
        Assert.Equal(
            StoreStatus.NotFound,
            (await store.ChangeStatus(999, new StatusChangeInput(1, RequestStatus.Accepted, null, null, null, null), Now)).Status);
    }

    [Fact]
    public async Task S0A_5_Changing_a_missing_entity_creates_nothing()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();

        await store.UpdateUser(999, "x", Role.Admin);
        await store.UpdateVehicle(999, Vehicle());
        await store.RenameCategory(999, "x");
        await store.SetVehicleActive(999, true);

        Assert.Equal(0, await store.CountUsers());
        Assert.Empty(await store.ListVehicles(true));
        Assert.Empty(await store.ListCategories(true));
    }

    [Fact]
    public async Task S0A_5_Repeating_a_flag_does_not_fail_or_change_anything()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = (await store.CreateUser(new NewUser("mech", "Mech", Role.Mechanic), "h", Now)).Value!;
        var vehicle = (await store.CreateVehicle(Vehicle(), Now)).Value!;
        var category = (await store.CreateCategory("Brakes")).Value!;

        for (var i = 0; i < 2; i++)
        {
            var user = await store.SetUserActive(mechanic.Id, false);
            Assert.Equal(StoreStatus.Ok, user.Status);
            Assert.False(user.Value!.IsActive);

            var car = await store.SetVehicleActive(vehicle.Id, false);
            Assert.Equal(StoreStatus.Ok, car.Status);
            Assert.False(car.Value!.IsActive);

            var cat = await store.SetCategoryActive(category.Id, false);
            Assert.Equal(StoreStatus.Ok, cat.Status);
            Assert.False(cat.Value!.IsActive);
        }

        Assert.Empty(await store.ListVehicles(false));
        Assert.Single(await store.ListVehicles(true));
    }

    [Fact]
    public async Task S0A_5_Unique_conflicts_return_a_code_instead_of_throwing()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();

        Assert.Equal(StoreStatus.Ok, (await store.CreateUser(new NewUser("boss", "Boss", Role.Admin), "h", Now)).Status);
        var login = await store.CreateUser(new NewUser("boss", "Other", Role.Mechanic), "h", Now);
        Assert.Equal(StoreStatus.Conflict, login.Status);
        Assert.Equal(ErrorCode.LoginTaken, login.Code);

        Assert.Equal(StoreStatus.Ok, (await store.CreateVehicle(Vehicle("A1", "\u0410412\u0412\u041A142"), Now)).Status);
        var fleet = await store.CreateVehicle(Vehicle("a1", "B2"), Now);
        Assert.Equal(ErrorCode.FleetNumberTaken, fleet.Code);
        var plate = await store.CreateVehicle(Vehicle("B2", "\u0430 412 \u0432\u043A 142"), Now);
        Assert.Equal(StoreStatus.Conflict, plate.Status);
        Assert.Equal(ErrorCode.PlateTaken, plate.Code);
        Assert.Single(await store.ListVehicles(true));

        var other = (await store.CreateVehicle(Vehicle("B2", "C3"), Now)).Value!;
        var update = await store.UpdateVehicle(other.Id, Vehicle("A1", "C3"));
        Assert.Equal(ErrorCode.FleetNumberTaken, update.Code);
        Assert.Equal("B2", (await store.GetVehicle(other.Id))!.FleetNumber);

        Assert.Equal(StoreStatus.Ok, (await store.CreateCategory("Brakes")).Status);
        var category = await store.CreateCategory("brakes");
        Assert.Equal(StoreStatus.Conflict, category.Status);
        Assert.Equal(ErrorCode.CategoryTaken, category.Code);
        var engine = (await store.CreateCategory("Engine")).Value!;
        var rename = await store.RenameCategory(engine.Id, "BRAKES");
        Assert.Equal(ErrorCode.CategoryTaken, rename.Code);
        Assert.Equal("Engine", (await store.GetCategory(engine.Id))!.Name);
    }

    [Fact]
    public async Task S0A_5_The_last_active_admin_cannot_be_removed()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var first = (await store.CreateUser(new NewUser("first", "First", Role.Admin), "h", Now)).Value!;

        var deactivate = await store.SetUserActive(first.Id, false);
        Assert.Equal(StoreStatus.Conflict, deactivate.Status);
        Assert.Equal(ErrorCode.LastAdmin, deactivate.Code);
        var demote = await store.UpdateUser(first.Id, "First", Role.Mechanic);
        Assert.Equal(ErrorCode.LastAdmin, demote.Code);
        var unchanged = (await store.GetUser(first.Id))!;
        Assert.True(unchanged.IsActive);
        Assert.Equal(Role.Admin, unchanged.Role);

        var second = (await store.CreateUser(new NewUser("second", "Second", Role.Admin), "h", Now)).Value!;
        Assert.Equal(StoreStatus.Ok, (await store.SetUserActive(first.Id, false)).Status);
        Assert.Equal(ErrorCode.LastAdmin, (await store.SetUserActive(second.Id, false)).Code);
        Assert.True((await store.GetUser(second.Id))!.IsActive);
    }

    [Fact]
    public async Task S0A_5_Credentials_are_found_by_the_folded_login_and_include_inactive_users()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = (await store.CreateUser(new NewUser("MECH", "Mech", Role.Mechanic), "secret-hash", Now)).Value!;
        Assert.Equal("mech", mechanic.Login);
        await store.SetUserActive(mechanic.Id, false);

        var found = await store.FindCredentials("mech");
        Assert.NotNull(found);
        Assert.Equal("secret-hash", found!.PasswordHash);
        Assert.False(found.User.IsActive);
    }

    [Theory]
    [InlineData("'", "has ' quote")]
    [InlineData(";", "semi;colon")]
    [InlineData("%", "per%cent")]
    [InlineData("_", "under_score")]
    [InlineData("\\", "back\\slash")]
    public async Task S0A_5_Query_meta_characters_are_stored_and_searched_literally(string query, string expected)
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var vehicle = (await store.CreateVehicle(Vehicle(), Now)).Value!;
        var category = (await store.CreateCategory("Brakes")).Value!;
        var descriptions = new[] { "plain", "has ' quote", "semi;colon", "per%cent", "under_score", "back\\slash" };
        var rows = descriptions
            .Select((text, index) => new ImportedRequest($"key-{index}", index + 2, vehicle.Id, category.Id, text, Urgency.Low, null, Now))
            .ToList();
        Assert.Equal(descriptions.Length, (await store.InsertImported(rows, Now)).Inserted);

        var page = await store.ListRequests(new RequestFilter(null, true, null, null, query, 1));

        Assert.Equal(1, page.Total);
        var details = await store.GetRequest(page.Items[0].Id);
        Assert.Equal(expected, details!.Request.Description);
    }

    [Fact]
    public async Task S0A_5_A_very_long_query_does_not_fail()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var page = await store.ListRequests(new RequestFilter(null, true, null, null, new string('x', 10000), 1));
        Assert.Equal(0, page.Total);
        Assert.Equal(1, page.PageCount);
    }

    [Fact]
    public async Task S2_4_The_store_refuses_a_repeated_number_or_plate_and_writes_nothing()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await store.CreateVehicle(new VehicleInput("A1", "\u0410412\u0412\u041A142", "Make", "Model", null, null), Now);

        var number = await store.CreateVehicle(new VehicleInput("a1", "X2", "Make", "Model", null, null), Now);
        var plate = await store.CreateVehicle(new VehicleInput("B2", "\u0430 412 \u0432\u043A 142", "Make", "Model", null, null), Now);

        Assert.Equal(ErrorCode.FleetNumberTaken, number.Code);
        Assert.Equal(ErrorCode.PlateTaken, plate.Code);
        Assert.Single(await store.ListVehicles(true));
    }

    private static async Task<(long Id, long UserId)> NewRequest(FleetStore store, string key = "k1", string email = "mech")
    {
        var user = (await store.CreateUser(new NewUser(email, "Mech " + email, Role.Mechanic), "hash", Now)).Value!;
        var car = (await store.CreateVehicle(Vehicle(email, "P" + email), Now)).Value!;
        var category = (await store.CreateCategory("Cat " + email)).Value!;
        await store.InsertImported(new[] { new ImportedRequest(key, 2, car.Id, category.Id, "text " + key, Urgency.Medium, null, Now.AddHours(-1)) }, Now);
        var page = await store.ListRequests(new RequestFilter(null, false, null, category.Id, null, 1));
        return (page.Items.Single().Id, user.Id);
    }

    [Fact]
    public async Task S4_5_A_valid_transition_changes_the_status_writes_a_log_row_and_moves_updated_at()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (id, userId) = await NewRequest(store);
        var later = Now.AddMinutes(30);

        var result = await store.ChangeStatus(id, new StatusChangeInput(userId, RequestStatus.Accepted, null, null, null, null), later);

        Assert.Equal(StoreStatus.Ok, result.Status);
        var request = result.Value!.Request;
        Assert.Equal(RequestStatus.Accepted, request.Status);
        Assert.Equal(later, request.UpdatedAt);
        var last = result.Value.Changes[^1];
        Assert.Equal((RequestStatus.New, RequestStatus.Accepted, userId, later), (last.FromStatus!.Value, last.ToStatus, last.UserId!.Value, last.At));
        Assert.Equal(2, result.Value.Changes.Count);
    }

    [Fact]
    public async Task S4_5_A_transition_that_is_not_allowed_gives_transition_not_allowed_and_changes_nothing()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (id, userId) = await NewRequest(store);
        var before = (await store.GetRequest(id))!;

        var result = await store.ChangeStatus(id, new StatusChangeInput(userId, RequestStatus.Closed, null, "work", null, null), Now.AddMinutes(30));

        Assert.Equal(StoreStatus.Conflict, result.Status);
        Assert.Equal(ErrorCode.TransitionNotAllowed, result.Code);
        var after = (await store.GetRequest(id))!;
        Assert.Equal(before.Request, after.Request);
        Assert.Equal(before.Changes, after.Changes);
    }

    [Fact]
    public async Task S4_7_Accepting_assigns_the_user_closing_sets_the_close_time_and_nothing_else_moves()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (id, userId) = await NewRequest(store, "a", "mech1");
        var (otherId, _) = await NewRequest(store, "b", "mech2");
        var untouched = (await store.GetRequest(otherId))!;
        var original = (await store.GetRequest(id))!.Request;
        var step = Now;

        async Task<RequestDetails> Move(RequestStatus to, string? diagnosis = null, string? work = null, string? parts = null)
        {
            step = step.AddMinutes(5);
            var result = await store.ChangeStatus(id, new StatusChangeInput(userId, to, diagnosis, work, parts, null), step);
            Assert.Equal(StoreStatus.Ok, result.Status);
            return result.Value!;
        }

        var accepted = await Move(RequestStatus.Accepted);
        Assert.Equal(userId, accepted.Request.AssignedUserId);
        Assert.Equal("Mech mech1", accepted.AssignedDisplayName);
        Assert.Null(accepted.Request.ClosedAt);

        await Move(RequestStatus.Diagnosing);
        var repair = await Move(RequestStatus.NeedsRepair, diagnosis: "worn pads");
        Assert.Equal("worn pads", repair.Request.DiagnosisText);
        await Move(RequestStatus.InRepair, parts: "pads x4");
        var checking = await Move(RequestStatus.Checking, work: "pads changed");
        Assert.Equal("pads changed", checking.Request.WorkDoneText);
        Assert.Equal("pads x4", checking.Request.PartsNote);
        var closed = await Move(RequestStatus.Closed);

        Assert.Equal(step, closed.Request.ClosedAt);
        Assert.Equal(step, closed.Request.UpdatedAt);
        Assert.Equal(userId, closed.Request.AssignedUserId);
        Assert.Equal((original.CreatedAt, original.ImportKey, original.VehicleId, original.CategoryId, original.Description, original.Urgency), (closed.Request.CreatedAt, closed.Request.ImportKey, closed.Request.VehicleId, closed.Request.CategoryId, closed.Request.Description, closed.Request.Urgency));
        Assert.Equal(7, closed.Changes.Count);
        var otherAfter = (await store.GetRequest(otherId))!;
        Assert.Equal(untouched.Request, otherAfter.Request);
        Assert.Equal(untouched.Changes, otherAfter.Changes);
    }

    [Fact]
    public async Task S4_8_The_same_status_again_changes_nothing_and_adds_no_log_row()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (id, userId) = await NewRequest(store);
        var input = new StatusChangeInput(userId, RequestStatus.Accepted, null, null, "ignored", null);
        await store.ChangeStatus(id, input, Now.AddMinutes(5));
        var once = (await store.GetRequest(id))!;

        var again = await store.ChangeStatus(id, input, Now.AddMinutes(50));

        Assert.Equal(StoreStatus.Ok, again.Status);
        var after = (await store.GetRequest(id))!;
        Assert.Equal(once.Request, after.Request);
        Assert.Equal(2, after.Changes.Count);
    }

    [Fact]
    public async Task S4_9_Two_clients_accepting_at_once_accept_the_request_once_and_both_succeed()
    {
        await using var db = await StoreFixture.Create();
        await using var first = await db.OpenStore();
        await using var second = await db.OpenStore();
        var (id, firstUser) = await NewRequest(first, "k", "mech1");
        var secondUser = (await first.CreateUser(new NewUser("mech2b", "Second", Role.Mechanic), "hash", Now)).Value!.Id;

        var results = await Task.WhenAll(
            first.ChangeStatus(id, new StatusChangeInput(firstUser, RequestStatus.Accepted, null, null, null, null), Now.AddMinutes(1)),
            second.ChangeStatus(id, new StatusChangeInput(secondUser, RequestStatus.Accepted, null, null, null, null), Now.AddMinutes(1)));

        Assert.All(results, r => Assert.Equal(StoreStatus.Ok, r.Status));
        var after = (await first.GetRequest(id))!;
        Assert.Equal(RequestStatus.Accepted, after.Request.Status);
        Assert.Single(after.Changes, c => c.ToStatus == RequestStatus.Accepted);
        Assert.Contains(after.Request.AssignedUserId, new long?[] { firstUser, secondUser });
        Assert.All(results, r => Assert.Equal(after.Request.AssignedUserId, r.Value!.Request.AssignedUserId));
    }

    [Fact]
    public async Task S6_4_A_failure_while_writing_the_notification_rolls_back_the_request_and_its_status_row()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        await store.CreateUser(new NewUser("mech", "Mech", Role.Mechanic), "hash", Now);
        var car = (await store.CreateVehicle(Vehicle("1", "P1"), Now)).Value!;
        var category = (await store.CreateCategory("Brakes")).Value!;
        await db.ExecuteAsync($"DROP TABLE \"{db.Schema}\".notifications");

        await Assert.ThrowsAnyAsync<Exception>(() =>
            store.InsertImported(new[] { new ImportedRequest("k", 2, car.Id, category.Id, "text", Urgency.High, null, Now) }, Now));

        var page = await store.ListRequests(new RequestFilter(null, false, null, null, null, 1));
        Assert.Equal(0, page.Total);
        await using var reader = new Npgsql.NpgsqlConnection(db.ConnectionString);
        await reader.OpenAsync();
        await using var count = new Npgsql.NpgsqlCommand("SELECT count(*) FROM status_changes", reader);
        Assert.Equal(0L, (long)(await count.ExecuteScalarAsync())!);
    }
}
