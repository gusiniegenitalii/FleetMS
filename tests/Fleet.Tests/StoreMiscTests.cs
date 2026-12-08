using Fleet.Core;
using Fleet.Data;
using Fleet.Tests.Helpers;
using Npgsql;

namespace Fleet.Tests;

public class StoreMiscTests
{
    private static readonly Instant Now = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private static async Task<User> Person(FleetStore store, string login, Role role = Role.Mechanic) =>
        (await store.CreateUser(new NewUser(login, char.ToUpperInvariant(login[0]) + login[1..], role), "h", Now)).Value!;

    private static ImportedRequest Row(string key, long vehicleId, long categoryId, Instant? at = null) =>
        new(key, 2, vehicleId, categoryId, "d", Urgency.Low, null, at ?? Now);

    private static async Task<(Vehicle Car, Category Category)> Fixtures(FleetStore store) =>
        ((await store.CreateVehicle(new VehicleInput("31", "A1", "Make", "Model", null, null), Now)).Value!,
         (await store.CreateCategory("Brakes")).Value!);

    [Fact]
    public async Task Notifications_are_paged_marked_read_once_and_kept_per_user()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var first = await Person(store, "mech1");
        var second = await Person(store, "mech2");
        var (car, category) = await Fixtures(store);
        await store.InsertImported(Enumerable.Range(0, 25).Select(i => Row($"k{i}", car.Id, category.Id, Now.AddMinutes(-i))).ToList(), Now);

        var page = await store.ListNotifications(first.Id, 1);
        Assert.Equal(20, page.Items.Count);
        Assert.Equal(2, page.PageCount);
        Assert.Equal(5, (await store.ListNotifications(first.Id, 2)).Items.Count);
        Assert.Equal(25, await store.CountUnread(first.Id));

        var target = page.Items[0];
        var marked = await store.MarkRead(first.Id, target.Id, Now.AddHours(1));
        Assert.Equal(StoreStatus.Ok, marked.Status);
        Assert.Equal(Now.AddHours(1), marked.Value!.ReadAt);
        var again = await store.MarkRead(first.Id, target.Id, Now.AddHours(2));
        Assert.Equal(Now.AddHours(1), again.Value!.ReadAt);
        Assert.Equal(24, await store.CountUnread(first.Id));
        Assert.Equal(StoreStatus.NotFound, (await store.MarkRead(second.Id, target.Id, Now)).Status);

        await store.MarkAllRead(first.Id, Now.AddHours(3));
        Assert.Equal(0, await store.CountUnread(first.Id));
        Assert.Equal(25, await store.CountUnread(second.Id));
    }

    [Fact]
    public async Task Stale_requests_notify_every_active_user_once()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = await Person(store, "mech");
        var admin = await Person(store, "boss", Role.Admin);
        var off = await Person(store, "off");
        await store.SetUserActive(off.Id, false);
        var (car, category) = await Fixtures(store);

        await store.InsertImported(new[] { Row("old", car.Id, category.Id) }, Now.AddHours(-5));
        await store.InsertImported(new[] { Row("edge", car.Id, category.Id) }, Now.AddHours(-4));
        await store.InsertImported(new[] { Row("fresh", car.Id, category.Id) }, Now.AddHours(-1));
        await store.InsertImported(new[] { Row("taken", car.Id, category.Id) }, Now.AddHours(-6));
        var taken = (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Items
            .Single(r => r.Description == "d" && r.CreatedAt == Now);
        _ = taken;

        Assert.Equal(0, await store.ScanStale(Now, 100));
        var created = await store.ScanStale(Now, 4);
        Assert.Equal(6, created);
        Assert.Equal(0, await store.ScanStale(Now, 4));
        Assert.Equal(3, (await store.ListNotifications(mechanic.Id, 1)).Items.Count(n => n.Kind == NotificationKind.Stale));
        Assert.Equal(3, (await store.ListNotifications(admin.Id, 1)).Items.Count(n => n.Kind == NotificationKind.Stale));
        Assert.Equal(0, (await store.ListNotifications(off.Id, 1)).Items.Count(n => n.Kind == NotificationKind.Stale));
    }

    [Fact]
    public async Task Accepted_requests_are_not_stale()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = await Person(store, "mech");
        var (car, category) = await Fixtures(store);
        await store.InsertImported(new[] { Row("k", car.Id, category.Id) }, Now.AddHours(-9));
        var id = (await store.ListHistory(new HistoryFilter(null, null, null, false, 1), Now)).Items[0].RequestId;
        await store.ChangeStatus(id, new StatusChangeInput(mechanic.Id, RequestStatus.Accepted, null, null, null, null), Now.AddHours(-8));

        Assert.Equal(0, await store.ScanStale(Now, 4));
    }

    [Fact]
    public async Task Analytics_input_holds_everything_created_before_the_end_of_the_period()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var (car, category) = await Fixtures(store);
        await store.InsertImported(
            new[] { Row("before", car.Id, category.Id, Now.AddDays(-40)), Row("inside", car.Id, category.Id, Now.AddDays(-2)), Row("after", car.Id, category.Id, Now.AddDays(1)) },
            Now);

        var input = await store.LoadAnalyticsInput(Now.AddDays(-30), Now);

        Assert.Single(input.Vehicles);
        Assert.Single(input.Categories);
        Assert.Equal(2, input.Requests.Count);
        Assert.Equal(2, input.Changes.Count);
    }

    [Fact]
    public async Task Catalog_lists_are_sorted_and_updates_are_stored()
    {
        await using var db = await StoreFixture.Create();
        await using var store = await db.OpenStore();
        var mechanic = await Person(store, "mech");
        await Person(store, "boss", Role.Admin);
        foreach (var number in new[] { "31", "9", "10", "31A" })
        {
            await store.CreateVehicle(new VehicleInput(number, "P" + number, "Make", "Model", null, null), Now);
        }

        var vehicles = await store.ListVehicles(true);
        Assert.Equal(new[] { "9", "10", "31", "31A" }, vehicles.Select(v => v.FleetNumber));
        Assert.Equal(2, (await store.ListUsers()).Count);

        var updated = await store.UpdateVehicle(vehicles[0].Id, new VehicleInput("9", "NEWPLATE", "Volvo", "FH", 10, new DateOnly(2026, 1, 1)));
        Assert.Equal("NEWPLATE", updated.Value!.PlateNumber);
        Assert.Equal(10, updated.Value.MileageKm);
        var usage = await store.UpdateVehicleUsage(vehicles[0].Id, 99, null);
        Assert.Equal(99, usage.Value!.MileageKm);
        Assert.Null(usage.Value.LastServiceOn);

        await store.CreateCategory("Zeta");
        var alpha = (await store.CreateCategory("alpha")).Value!;
        await store.SetCategoryActive(alpha.Id, false);
        Assert.Equal(new[] { "Zeta" }, (await store.ListCategories(false)).Select(c => c.Name));
        Assert.Equal(new[] { "alpha", "Zeta" }, (await store.ListCategories(true)).Select(c => c.Name));
        var renamed = await store.RenameCategory(alpha.Id, "alpha");
        Assert.Equal(StoreStatus.Ok, renamed.Status);

        var password = await store.SetPasswordHash(mechanic.Id, "new-hash");
        Assert.Equal(StoreStatus.Ok, password.Status);
        Assert.Equal("new-hash", (await store.FindCredentials("mech"))!.PasswordHash);
        var role = await store.UpdateUser(mechanic.Id, "Renamed", Role.Admin);
        Assert.Equal(Role.Admin, role.Value!.Role);
        Assert.Equal("Renamed", role.Value.DisplayName);
    }

    [Fact]
    public async Task An_unreachable_server_is_reported_as_unavailable()
    {
        var admin = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("FLEET_TEST_DB")) { Port = 1, Timeout = 3, Pooling = false };

        var error = await Assert.ThrowsAsync<FleetStoreException>(() => FleetStore.Open(admin.ConnectionString));

        Assert.Equal(ErrorCode.DatabaseUnavailable, error.Code);
    }

    [Fact]
    public async Task A_missing_database_is_reported_as_unavailable()
    {
        var admin = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("FLEET_TEST_DB")) { Database = "no_such_db_" + Guid.NewGuid().ToString("N"), Pooling = false };

        var error = await Assert.ThrowsAsync<FleetStoreException>(() => FleetStore.Open(admin.ConnectionString));

        Assert.Equal(ErrorCode.DatabaseUnavailable, error.Code);
    }

    [Fact]
    public async Task An_unknown_role_is_reported_as_access_denied()
    {
        var admin = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("FLEET_TEST_DB")) { Username = "no_such_role_" + Guid.NewGuid().ToString("N"), Pooling = false };

        var error = await Assert.ThrowsAsync<FleetStoreException>(() => FleetStore.Open(admin.ConnectionString));

        Assert.Equal(ErrorCode.DatabaseAccessDenied, error.Code);
    }

    [Fact]
    public async Task Disposing_a_store_twice_is_harmless()
    {
        await using var db = await StoreFixture.Create();
        var store = await db.OpenStore();
        await store.DisposeAsync();
        await store.DisposeAsync();
    }
}
